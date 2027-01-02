// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:project ../src/VeyloraRx.Recovery/VeyloraRx.Recovery.csproj
#:property TargetFramework=net11.0-windows

using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;
using VeyloraRx.Layout;
using VeyloraRx.Recovery;
using VeyloraRx.Tools;

const string Product = "VeyloraRx";

if (!Environment.Is64BitProcess || args is not ["--verify-takeover"] || Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true"
    || Environment.GetEnvironmentVariable("VEYLORARX_RUNNER") != "github-hosted"
    || string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("RUNNER_TEMP")))
{
    throw new InvalidOperationException("This probe requires the disposable GitHub-hosted Windows verification job.");
}

if (Process.GetProcessesByName(Product).Length != 0)
{
    throw new InvalidOperationException("The runner must have no previous instance.");
}

RecoveryProbe.Scenarios.Verify(Console.Out);

namespace VeyloraRx.Tools
{
    /// <summary>Reads the original taskbar handles without posting any visibility changes.</summary>
    [DebuggerDisplay("{Count} original taskbars")]
    internal sealed partial class RecoveryProbe
    {
        /// <summary>Window class shared by desktop panels and bars.</summary>
        private const string SurfaceClass = "Static";

        /// <summary>Taskbars that were visible before the packaged host started.</summary>
        private readonly List<RecoveryWindowIdentity> _original = [];

        /// <summary>Desktop geometry before the packaged host created any appbar.</summary>
        private readonly DisplayMonitor[] _displays = MonitorTopology.Enumerate();

        /// <summary>Checks class, shell ownership and process lifetime.</summary>
        private readonly WindowsRecoveryJournalPlatform _platform = new();

        /// <summary>Trigger for recovery with the test UI paused.</summary>
        internal enum StallKind
        {
            /// <summary>Wait for the missed health probes.</summary>
            Watchdog = 0,

            /// <summary>Use emergency keyboard input.</summary>
            Shortcut = 1,

            /// <summary>Stop the verified test guard while the UI is paused.</summary>
            GuardLoss = 2,
        }

        /// <summary>Gets the number of originally visible taskbars.</summary>
        internal int Count => _original.Count;

        /// <summary>Records the real Explorer baseline before any ownership attempt.</summary>
        /// <returns>Original visible surfaces for this runner.</returns>
        /// <exception cref="InvalidOperationException">No suitable baseline is available.</exception>
        internal static RecoveryProbe Capture()
        {
            var baseline = new RecoveryProbe();
            baseline.Record("Shell_TrayWnd");
            if (baseline.Count == 0 || File.Exists(WindowsRecoveryJournalPlatform.JournalPath))
            {
                throw new InvalidOperationException("A visible Explorer primary and a clean journal are required.");
            }

            baseline.Record("Shell_SecondaryTrayWnd");
            return baseline;
        }

        /// <summary>Reads the guard's final status through the handle retained before host loss.</summary>
        /// <param name="process">Guard process whose lifetime was verified.</param>
        /// <param name="code">Process exit code.</param>
        /// <returns>Whether the operating system returned a status.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static partial bool GetExitCodeProcess(SafeProcessHandle process, out uint code);

        /// <summary>Pauses first-instance recovery until the independent repair process signals.</summary>
        /// <param name="host">Newly launched owner.</param>
        /// <param name="barrier">Journal mutex held by this thread.</param>
        /// <param name="repair">Packaged repair command.</param>
        /// <returns>The repair peer to await after releasing the barrier.</returns>
        /// <exception cref="TimeoutException">No startup request arrived in time.</exception>
        internal static Process InterruptStartup(Process host, Mutex barrier, ProcessStartInfo repair)
        {
            const string Instance = @"Local\VeyloraRx.Desktop";
            const int DeadlineMilliseconds = 1500;
            try
            {
                var start = Stopwatch.GetTimestamp();
                while (!host.HasExited && Stopwatch.GetElapsedTime(start).TotalMilliseconds < DeadlineMilliseconds)
                {
                    if (Mutex.TryOpenExisting(Instance, out var owner))
                    {
                        using var instance = owner;
                        using var reveal = EventWaitHandle.OpenExisting($"{Instance}.Reveal");
                        var peer = Process.Start(repair)!;
                        if (reveal.WaitOne(Math.Max(0, DeadlineMilliseconds - (int)Stopwatch.GetElapsedTime(start).TotalMilliseconds)))
                        {
                            return peer;
                        }

                        peer.Dispose();
                        break;
                    }

                    Thread.Sleep(1);
                }

                throw new TimeoutException("The restore peer did not signal during startup.");
            }
            finally
            {
                barrier.ReleaseMutex();
            }
        }

        /// <summary>Stops both verified peers while normal replay is blocked.</summary>
        /// <param name="host">Host launched by the probe.</param>
        /// <param name="guard">Verified guard child.</param>
        /// <param name="barrier">Session journal mutex.</param>
        /// <exception cref="TimeoutException">The journal or either process remained busy.</exception>
        internal static void StopPair(Process host, Process guard, Mutex barrier)
        {
            const int WaitMilliseconds = 15_000;
            if (!barrier.WaitOne(WaitMilliseconds))
            {
                throw new TimeoutException("Cannot lock the active journal.");
            }

            try
            {
                guard.Kill();
                host.Kill();
                if (!host.WaitForExit(WaitMilliseconds) || !guard.WaitForExit(WaitMilliseconds))
                {
                    throw new TimeoutException("Both recovery peers must exit before cold repair.");
                }
            }
            finally
            {
                barrier.ReleaseMutex();
            }
        }

        /// <summary>Requires a committed transaction for the exact packaged owner and hidden taskbars.</summary>
        /// <param name="host">Owner process created by this probe.</param>
        /// <exception cref="InvalidDataException">Ownership or visibility mismatched.</exception>
        internal void CheckHidden(Process host)
        {
            const int PageSize = 4096;
            const int Copies = 2;
            var bytes = File.ReadAllBytes(WindowsRecoveryJournalPlatform.JournalPath);
            if (bytes.Length != PageSize * Copies || !MatchesOwner(bytes.AsSpan(0, PageSize), host)
                || !MatchesOwner(bytes.AsSpan(PageSize), host) || !OriginalVisibility(false))
            {
                throw new InvalidDataException("Packaged takeover did not hide the original taskbars under a durable owner.");
            }
        }

        /// <summary>Waits for visible originals and journal retirement without issuing repair requests.</summary>
        /// <exception cref="TimeoutException">Windows did not recover within the deadline.</exception>
        internal void WaitForRecovery()
        {
            const int TimeoutSeconds = 20;
            const int PollMilliseconds = 50;
            var start = Stopwatch.GetTimestamp();
            do
            {
                if (!File.Exists(WindowsRecoveryJournalPlatform.JournalPath) && OriginalVisibility(true))
                {
                    return;
                }

                Thread.Sleep(PollMilliseconds);
            }
            while (Stopwatch.GetElapsedTime(start) < TimeSpan.FromSeconds(TimeoutSeconds));

            throw new TimeoutException("The original Explorer taskbars or journal did not recover.");
        }

        /// <summary>Checks the same handles and Explorer lifetime across each transition.</summary>
        /// <param name="expected">Required visibility.</param>
        /// <returns>Whether all original taskbars match.</returns>
        internal bool OriginalVisibility(bool expected)
        {
            foreach (var item in _original)
            {
                if (!_platform.Matches(item) || Visible((nint)item.Handle) != expected)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Requires stable monitors and either real reservation or full release.</summary>
        /// <param name="reserved">True to require a changed work area during takeover.</param>
        /// <exception cref="InvalidOperationException">The runner display configuration changed.</exception>
        /// <exception cref="TimeoutException">The requested change in desktop work area was not observed.</exception>
        internal void RequireWorkArea(bool reserved)
        {
            const int TimeoutMilliseconds = 2500;
            const int PollMilliseconds = 50;
            var start = Stopwatch.GetTimestamp();
            DisplayMonitor[] current;
            do
            {
                current = MonitorTopology.Enumerate();
                if (current.Length == 0 || current.Length != _displays.Length)
                {
                    throw new InvalidOperationException("Monitor count changed during recovery.");
                }

                var changed = false;
                foreach (var original in _displays)
                {
                    var matching = Array.Find(current, item => item.Handle == original.Handle);
                    if (matching with { WorkArea = original.WorkArea } != original)
                    {
                        throw new InvalidOperationException($"Monitor identity or geometry changed for {original.Name}.");
                    }

                    changed |= original.WorkArea != matching.WorkArea;
                }

                if (changed == reserved)
                {
                    return;
                }

                Thread.Sleep(PollMilliseconds);
            }
            while (Stopwatch.GetElapsedTime(start).TotalMilliseconds < TimeoutMilliseconds);

            throw new TimeoutException($"Expected reserved={reserved}. Baseline {string.Join(" | ", _displays)}. Observed {string.Join(" | ", current)}.");
        }

        /// <summary>Finds an exact native list entry with a bounded cross-process message.</summary>
        /// <param name="list">Verified result control.</param>
        /// <param name="message">List lookup message.</param>
        /// <param name="after">Search origin.</param>
        /// <param name="text">Exact fixture title.</param>
        /// <param name="flags">Timeout behavior.</param>
        /// <param name="timeout">Milliseconds.</param>
        /// <param name="result">Matching index or a negative error.</param>
        /// <returns>Nonzero on delivery.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("user32.dll", EntryPoint = "SendMessageTimeoutW", StringMarshalling = StringMarshalling.Utf16)]
        private static partial nint FindResult(nint list, uint message, nuint after, string text, uint flags, uint timeout, out nint result);

        /// <summary>Looks up one taskbar by class in desktop order.</summary>
        /// <param name="parent">Desktop parent.</param>
        /// <param name="after">Previous window.</param>
        /// <param name="name">Window class.</param>
        /// <param name="title">Optional title.</param>
        /// <returns>Matching handle.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("user32.dll", EntryPoint = "FindWindowExW", StringMarshalling = StringMarshalling.Utf16)]
        private static partial nint FindWindow(nint parent, nint after, string name, string? title);

        /// <summary>Observes the Windows visibility flag.</summary>
        /// <param name="window">Original taskbar.</param>
        /// <returns>Whether the surface is visible.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("user32.dll", EntryPoint = "IsWindowVisible")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool Visible(nint window);

        /// <summary>Compares one fixed-width identity without mutating the journal.</summary>
        /// <param name="entry">Serialized surface.</param>
        /// <param name="item">Baseline identity.</param>
        /// <returns>Whether the original window is recorded.</returns>
        private static bool Recorded(ReadOnlySpan<byte> entry, in RecoveryWindowIdentity item)
        {
            const int ProcessOffset = 8;
            const int StartOffset = 12;
            const int SessionOffset = 20;
            const int RoleOffset = 24;
            return BitConverter.ToInt64(entry) == item.Handle
                && BitConverter.ToInt32(entry[ProcessOffset..]) == item.Explorer.ProcessId
                && BitConverter.ToInt64(entry[StartOffset..]) == item.Explorer.CreationTicks
                && BitConverter.ToInt32(entry[SessionOffset..]) == item.Explorer.SessionId
                && entry[RoleOffset] == (item.Secondary ? 1 : 0);
        }

        /// <summary>Validates the guarded page header against the live host lifetime.</summary>
        /// <param name="page">A single recovery record.</param>
        /// <param name="host">Original owner.</param>
        /// <returns>Whether the record identifies this owner and surface count.</returns>
        private bool MatchesOwner(ReadOnlySpan<byte> page, Process host)
        {
            const int Format = 0x46525832;
            const int Created = 8;
            const int Session = 16;
            const int Entries = 20;
            return BitConverter.ToInt32(page) == Format && BitConverter.ToInt32(page[sizeof(int)..]) == host.Id
                && BitConverter.ToInt64(page[Created..]) == host.StartTime.ToUniversalTime().Ticks
                && BitConverter.ToInt32(page[Session..]) == host.SessionId && BitConverter.ToInt32(page[Entries..]) == Count && ContainsOriginals(page);
        }

        /// <summary>Requires each original handle, role and Explorer lifetime in this journal copy.</summary>
        /// <param name="page">Guarded page with a verified entry count.</param>
        /// <returns>Whether the full baseline is represented.</returns>
        private bool ContainsOriginals(ReadOnlySpan<byte> page)
        {
            const int Header = 24;
            const int Entry = 26;
            foreach (var item in _original)
            {
                var found = false;
                for (var i = 0; i < Count; i++)
                {
                    if (!Recorded(page.Slice(Header + (i * Entry), Entry), item))
                    {
                        continue;
                    }

                    found = true;
                    break;
                }

                if (!found)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Enumerates only verified, visible taskbars with a bounded walk.</summary>
        /// <param name="name">Windows taskbar class.</param>
        /// <exception cref="InvalidOperationException">Enumeration failed to converge.</exception>
        private void Record(string name)
        {
            const int Maximum = 128;
            nint after = 0;
            for (var i = 0; i < Maximum; i++)
            {
                after = FindWindow(0, after, name, null);
                if (after == 0)
                {
                    return;
                }

                if (!Visible(after))
                {
                    continue;
                }

                var identity = WindowsRecoveryJournalPlatform.Capture(after);
                if (_platform.Matches(identity))
                {
                    _original.Add(identity);
                }
            }

            throw new InvalidOperationException("Unstable taskbar enumeration.");
        }

        /// <summary>Runs the hosted checks against separate lifetimes of the same package.</summary>
        internal static class Scenarios
        {
            /// <summary>Desktop running with Explorer available.</summary>
            private const string Alongside = "alongside";

            /// <summary>Safe launch argument.</summary>
            private const string Safe = "--safe";

            /// <summary>Independent recovery argument.</summary>
            private const string Repair = "--restore";

            /// <summary>Active guarded mode.</summary>
            private const string Takeover = "takeover";

            /// <summary>Latched Windows mode.</summary>
            private const string Revealed = "revealed";

            /// <summary>Explicit reactivation command.</summary>
            private const string Resume = "resume";

            /// <summary>Bound on peer shutdown.</summary>
            private const int WaitMilliseconds = 15_000;

            /// <summary>Packaged command client.</summary>
            private const string Client = "VeyloraRxCtl.exe";

            /// <summary>Packaged desktop executable.</summary>
            private const string Host = "VeyloraRx.exe";

            /// <summary>Desktop status query.</summary>
            private const string Status = "status";

            /// <summary>Failure envelope.</summary>
            private const string Error = "error";

            /// <summary>Successful reply.</summary>
            private const string Success = "ok";

            /// <summary>Runs each scenario with a fresh desktop owner.</summary>
            /// <param name="output">Probe output.</param>
            internal static void Verify(TextWriter output)
            {
                VerifyTakeover(output);
                VerifyColdRepair(output, Repair);
                VerifyColdRepair(output, Safe);
                VerifyEmergency(output);
            }

            /// <summary>Verifies live recovery after independent requests and process loss.</summary>
            /// <param name="output">Probe output.</param>
            /// <exception cref="InvalidOperationException">The packaged process returned an unexpected result.</exception>
            private static void VerifyTakeover(TextWriter output)
            {
                var baseline = Capture();
                var launch = Stopwatch.GetTimestamp();
                using var host = Process.Start(new ProcessStartInfo(Preview(Host)) { UseShellExecute = false })!;
                try
                {
                    WaitForHost(host, Takeover);
                    baseline.CheckHidden(host);
                    output.WriteLine($"Guarded launch reached verified takeover in {Stopwatch.GetElapsedTime(launch).TotalMilliseconds:F1} ms.");
                    VerifyDuplicate(host, baseline, output);
                    foreach (var command in new[] { Safe, Repair })
                    {
                        RunPeer(command);
                        baseline.WaitForRecovery();
                        Expect(0, Success, Revealed, Status);
                        Expect(0, Success, Resume, Resume);
                        Expect(0, Success, Takeover, Status);
                        baseline.CheckHidden(host);
                    }

                    VerifyGuardLoss(host, baseline, output);

                    // Retain the replacement guard so host loss also verifies the new handshake.
                    using var guard = GuardChild.Open(host, Preview(Host));

                    // An enumerated Process can otherwise reopen by PID after the short-lived guard exits.
                    var guardHandle = guard.SafeHandle;
                    var start = Stopwatch.GetTimestamp();
                    host.Kill();
                    if (!host.WaitForExit(WaitMilliseconds) || !guard.WaitForExit(WaitMilliseconds)
                        || !GetExitCodeProcess(guardHandle, out var exitCode) || exitCode != 0)
                    {
                        throw new InvalidOperationException("The independent guard did not finish cleanly after host loss.");
                    }

                    baseline.WaitForRecovery();
                    output.WriteLine($"Guard recovered {baseline.Count} Explorer taskbars after host loss in {Stopwatch.GetElapsedTime(start).TotalMilliseconds:F0} ms.");
                    RunPeer(Repair);
                    baseline.WaitForRecovery();
                    output.WriteLine("Verified duplicate safe launch, independent restore, resume, host crash and repeated repair.");
                }
                catch
                {
                    if (!host.HasExited)
                    {
                        host.Kill();
                        _ = host.WaitForExit(WaitMilliseconds);
                    }

                    RunPeer(Repair);
                    throw;
                }
            }

            /// <summary>Stops the guard and verifies replacement after explicit Resume.</summary>
            /// <param name="host">Owned desktop.</param>
            /// <param name="baseline">Original Explorer windows.</param>
            /// <param name="log">Probe output.</param>
            /// <exception cref="TimeoutException">The process did not respond before the deadline.</exception>
            /// <exception cref="InvalidOperationException">The packaged process returned an unexpected result.</exception>
            private static void VerifyGuardLoss(Process host, RecoveryProbe baseline, TextWriter log)
            {
                const int HealthIntervalMilliseconds = 1200;
                using var guard = GuardChild.Open(host, Preview(Host));
                var start = Stopwatch.GetTimestamp();
                guard.Kill();
                if (!guard.WaitForExit(WaitMilliseconds))
                {
                    throw new TimeoutException("The original guard did not exit.");
                }

                baseline.WaitForRecovery();
                var elapsed = Stopwatch.GetElapsedTime(start);
                WaitForHost(host, Revealed);
                Thread.Sleep(HealthIntervalMilliseconds);
                Expect(0, Success, Revealed, Status);
                baseline.WaitForRecovery();
                log.WriteLine($"Host recovered {baseline.Count} Explorer taskbars after guard loss in {elapsed.TotalMilliseconds:F0} ms.");

                Expect(0, Success, Resume, Resume);
                Expect(0, Success, Takeover, Status);
                baseline.CheckHidden(host);
                if (host.HasExited)
                {
                    throw new InvalidOperationException("Guard replacement lost the original host.");
                }
            }

            /// <summary>Requires a duplicate default launch to reuse the existing guarded owner and its journal.</summary>
            /// <param name="host">Original packaged desktop.</param>
            /// <param name="baseline">Original taskbar identities.</param>
            /// <param name="log">Timing output.</param>
            /// <exception cref="InvalidOperationException">The duplicate displaced the original takeover.</exception>
            private static void VerifyDuplicate(Process host, RecoveryProbe baseline, TextWriter log)
            {
                var journal = File.ReadAllBytes(WindowsRecoveryJournalPlatform.JournalPath);
                using var guard = GuardChild.Open(host, Preview(Host));
                var start = Stopwatch.GetTimestamp();
                RunPeer(string.Empty);
                WaitForPanel(host, "Settings");
                var elapsed = Stopwatch.GetElapsedTime(start);
                Expect(0, Success, Takeover, Status);
                baseline.CheckHidden(host);
                if (guard.HasExited || !journal.AsSpan().SequenceEqual(File.ReadAllBytes(WindowsRecoveryJournalPlatform.JournalPath)))
                {
                    throw new InvalidOperationException("A duplicate desktop launch replaced the guard or takeover journal.");
                }

                log.WriteLine($"Duplicate launch reached the owner's Settings panel in {elapsed.TotalMilliseconds:F1} ms with the same guard and journal.");
            }

            /// <summary>Restarts without takeover after abrupt loss of both recovery peers.</summary>
            /// <param name="baseline">Original taskbar identities.</param>
            /// <param name="log">Timing output.</param>
            private static void VerifySafeRestart(RecoveryProbe baseline, TextWriter log)
            {
                var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                var first = CreateSearchFixture(documents);
                var second = CreateSearchFixture(documents);
                var start = Stopwatch.GetTimestamp();
                using var host = Process.Start(new ProcessStartInfo(Preview(Host), Safe) { UseShellExecute = false })!;
                try
                {
                    baseline.WaitForRecovery();
                    var restored = Stopwatch.GetElapsedTime(start);
                    WaitForHost(host, Alongside);
                    WaitForPanel(host, "Search");
                    log.WriteLine($"Safe restart restored Explorer in {restored.TotalMilliseconds:F1} ms. Search and status observed at {Stopwatch.GetElapsedTime(start).TotalMilliseconds:F1} ms.");
                    VerifySearch(host, first, "first", log);
                    VerifySearch(host, second, "repeat", log);
                    VerifySearch(host, first, "return", log);
                    Expect(0, Success, Alongside, Status);
                    baseline.WaitForRecovery();
                    Expect(0, "handed_off", "quit", "quit");
                    CheckPeer(host, Safe);
                    baseline.WaitForRecovery();
                    baseline.RequireWorkArea(false);
                }
                finally
                {
                    if (!host.HasExited)
                    {
                        host.Kill();
                        _ = host.WaitForExit(WaitMilliseconds);
                    }
                }
            }

            /// <summary>Creates a unique empty file in the disposable runner's personal file index.</summary>
            /// <param name="documents">Runner documents directory.</param>
            /// <returns>Unique result title.</returns>
            /// <exception cref="DirectoryNotFoundException">The personal file root is unavailable.</exception>
            private static string CreateSearchFixture(string documents)
            {
                if (!Directory.Exists(documents))
                {
                    throw new DirectoryNotFoundException("A local Documents folder is required for the hosted search probe.");
                }

                var name = $"VeyloraProbe{Guid.NewGuid():N}.txt";
                using var file = new FileStream(Path.Join(documents, name), FileMode.CreateNew, FileAccess.Write);
                return name;
            }

            /// <summary>Measures client launch through publication of the exact file name in the visible native list.</summary>
            /// <param name="host">Packaged safe owner.</param>
            /// <param name="name">Expected filename.</param>
            /// <param name="phase">Measurement label.</param>
            /// <param name="log">Timing output.</param>
            private static void VerifySearch(Process host, string name, string phase, TextWriter log)
            {
                const string Search = "search";
                var start = Stopwatch.GetTimestamp();
                Expect(0, Success, Search, Search, Path.GetFileNameWithoutExtension(name));
                var reply = Stopwatch.GetElapsedTime(start);
                WaitForPanel(host, "Search", name);
                log.WriteLine($"Indexed search {phase} command_ms={reply.TotalMilliseconds:F1} visible_result_ms={Stopwatch.GetElapsedTime(start).TotalMilliseconds:F1}");
            }

            /// <summary>Waits for the owning process to display the requested panel and optional result.</summary>
            /// <param name="host">Original desktop process.</param>
            /// <param name="page">Panel name.</param>
            /// <param name="result">Optional exact result title.</param>
            /// <exception cref="TimeoutException">The requested content was never observed.</exception>
            private static void WaitForPanel(Process host, string page, string? result = null)
            {
                const int PollMilliseconds = 5;
                const int TimeoutMilliseconds = 250;
                const uint FindExact = 0x01A2;
                const uint AbortHung = 0x23;
                var operations = new GuardOperations();
                var title = $"VeyloraRx  /  {page}";
                var start = Stopwatch.GetTimestamp();
                while (!host.HasExited && Stopwatch.GetElapsedTime(start).TotalMilliseconds < WaitMilliseconds)
                {
                    var panel = FindWindow(0, 0, SurfaceClass, title);
                    if (operations.ValidateOwner(host.Id, panel) && Visible(panel))
                    {
                        if (result is null)
                        {
                            return;
                        }

                        var list = FindWindow(panel, 0, "ListBox", null);
                        if (operations.ValidateOwner(host.Id, list) && Visible(list)
                            && FindResult(list, FindExact, nuint.MaxValue, result, AbortHung, TimeoutMilliseconds, out var row) != 0 && row >= 0)
                        {
                            return;
                        }
                    }

                    Thread.Sleep(PollMilliseconds);
                }

                throw new TimeoutException($"The packaged desktop did not display the requested {page} content.");
            }

            /// <summary>Interrupts startup and then verifies cold repair of an orphaned transaction.</summary>
            /// <param name="log">Probe output.</param>
            /// <param name="command">Independent repair or a second safe launch.</param>
            /// <exception cref="InvalidOperationException">The packaged process returned an unexpected result.</exception>
            private static void VerifyColdRepair(TextWriter log, string command)
            {
                var baseline = Capture();
                var path = Path.GetFullPath(WindowsRecoveryJournalPlatform.JournalPath);
                var key = SHA256.HashData(Encoding.UTF8.GetBytes(path.ToUpperInvariant()));
                using var barrier = new Mutex(false, $@"Local\VeyloraRx.Journal.{Convert.ToHexString(key)}");
                if (!barrier.WaitOne(0))
                {
                    throw new InvalidOperationException("The recovery journal is already busy.");
                }

                using var host = Process.Start(new ProcessStartInfo(Preview(Host)) { UseShellExecute = false })!;
                try
                {
                    using var peer = InterruptStartup(host, barrier, new(Preview(Host), command) { UseShellExecute = false });
                    CheckPeer(peer, command);
                    WaitForHost(host, Revealed);
                    baseline.WaitForRecovery();
                    log.WriteLine($"Verified independent Reveal via {command} during packaged startup.");

                    Expect(0, Success, Resume, Resume);
                    Expect(0, Success, Takeover, Status);
                    using var guard = GuardChild.Open(host, Preview(Host));
                    baseline.CheckHidden(host);
                    var journal = File.ReadAllBytes(path);
                    StopPair(host, guard, barrier);
                    if (!baseline.OriginalVisibility(false) || !journal.AsSpan().SequenceEqual(File.ReadAllBytes(path)))
                    {
                        throw new InvalidOperationException("Expected both peers gone with an intact orphaned transaction.");
                    }

                    if (command == Safe)
                    {
                        VerifySafeRestart(baseline, log);
                        return;
                    }

                    var start = Stopwatch.GetTimestamp();
                    RunPeer(Repair);
                    baseline.WaitForRecovery();
                    log.WriteLine($"Cold repair recovered {baseline.Count} Explorer taskbars after losing both peers in {Stopwatch.GetElapsedTime(start).TotalMilliseconds:F0} ms.");
                    RunPeer(Repair);
                    baseline.WaitForRecovery();
                }
                catch
                {
                    if (!host.HasExited)
                    {
                        host.Kill();
                        _ = host.WaitForExit(WaitMilliseconds);
                    }

                    RunPeer(Repair);
                    throw;
                }
            }

            /// <summary>Exercises a shortcut conflict and recovery after the conflict clears.</summary>
            /// <param name="log">Probe output.</param>
            private static void VerifyEmergency(TextWriter log)
            {
                var baseline = Capture();
                var operations = new GuardOperations();
                using var host = new Process { StartInfo = new(Preview(Host)) { UseShellExecute = false } };
                Emergency.Reserve(operations);
                var started = false;
                try
                {
                    try
                    {
                        started = host.Start();
                        WaitForHost(host, Alongside);
                        baseline.WaitForRecovery();
                    }
                    finally
                    {
                        Emergency.Release(operations);
                    }

                    log.WriteLine("Verified Explorer remained available during a Ctrl+Shift+F11 conflict.");
                    RunPeer(Repair);
                    WaitForHost(host, Revealed);
                    Expect(0, Success, Resume, Resume);
                    Expect(0, Success, Takeover, Status);
                    baseline.CheckHidden(host);
                    Trigger(host, baseline, operations, log);
                    VerifyStall(host, baseline, operations, log, StallKind.Watchdog);
                    VerifyStall(host, baseline, operations, log, StallKind.Shortcut);
                    VerifyStall(host, baseline, operations, log, StallKind.GuardLoss);
                    Shutdown(host, baseline, operations, log);
                }
                catch
                {
                    if (started && !host.HasExited)
                    {
                        host.Kill();
                        _ = host.WaitForExit(WaitMilliseconds);
                    }

                    RunPeer(Repair);
                    throw;
                }
            }

            /// <summary>Measures emergency recovery through the Windows keyboard queue.</summary>
            /// <param name="host">Owned desktop.</param>
            /// <param name="baseline">Original Explorer windows.</param>
            /// <param name="operations">Native guard operations.</param>
            /// <param name="log">Probe output.</param>
            private static void Trigger(Process host, RecoveryProbe baseline, GuardOperations operations, TextWriter log)
            {
                using var first = GuardChild.Open(host, Preview(Host));
                var handle = first.SafeHandle;
                var start = Stopwatch.GetTimestamp();
                Emergency.Press();
                baseline.WaitForRecovery();
                var elapsed = Stopwatch.GetElapsedTime(start);
                WaitForHost(host, Revealed);
                Emergency.CheckControls(host, operations);
                CheckGuardExit(first, handle);
                log.WriteLine($"Injected Ctrl+Shift+F11 restored {baseline.Count} Explorer taskbars in {elapsed.TotalMilliseconds:F0} ms. Resume and Quit are visible.");
            }

            /// <summary>Checks native access before allowing the desktop to process its queued Reveal.</summary>
            /// <param name="host">Retained test desktop.</param>
            /// <param name="baseline">Original Explorer taskbars.</param>
            /// <param name="operations">Session validation and visibility checks.</param>
            /// <param name="log">Probe output.</param>
            /// <param name="kind">Recovery trigger during the stall.</param>
            /// <exception cref="InvalidOperationException">The original surface did not withdraw on resumption.</exception>
            private static void VerifyStall(Process host, RecoveryProbe baseline, GuardOperations operations, TextWriter log, StallKind kind)
            {
                Expect(0, Success, Resume, Resume);
                Expect(0, Success, Takeover, Status);
                baseline.CheckHidden(host);
                using var guard = GuardChild.Open(host, Preview(Host));
                var bar = FindWindow(0, 0, SurfaceClass, "VeyloraRx Desktop");
                baseline.RequireWorkArea(true);
                var result = StalledDesktop.Observe(host, bar, guard, baseline, operations, kind);
                log.WriteLine($"Verified changed work area during takeover and original work areas on {baseline._displays.Length} monitors before UI resumption.");
                log.WriteLine($"Verified {baseline.Count} original Explorer taskbars above the stalled desktop before UI resumption.");
                log.WriteLine($"Stalled UI trigger={kind} taskbar recovery={result.Elapsed.TotalMilliseconds:F0} ms withdrawn={result.Withdrawn} guard={result.Code}.");
                WaitForHost(host, Revealed);
                baseline.WaitForRecovery();
                baseline.RequireWorkArea(false);
                Emergency.CheckControls(host, operations);
                if (!operations.ValidateOwner(host.Id, bar) || !operations.HostWithdrawn(bar, host.Id))
                {
                    throw new InvalidOperationException("The resumed desktop did not withdraw its shell surfaces.");
                }
            }

            /// <summary>Requests clean shutdown without first revealing Windows.</summary>
            /// <param name="host">Owned desktop.</param>
            /// <param name="baseline">Original Explorer windows.</param>
            /// <param name="operations">Native guard operations.</param>
            /// <param name="log">Probe output.</param>
            /// <exception cref="InvalidOperationException">The packaged process returned an unexpected result.</exception>
            private static void Shutdown(Process host, RecoveryProbe baseline, GuardOperations operations, TextWriter log)
            {
                const string Quit = "quit";
                Expect(0, Success, Resume, Resume);
                Expect(0, Success, Takeover, Status);
                baseline.CheckHidden(host);
                using var guard = GuardChild.Open(host, Preview(Host));
                var handle = guard.SafeHandle;
                Expect(0, "handed_off", Quit, Quit);
                if (!host.WaitForExit(WaitMilliseconds) || host.WaitForExitStatus().ExitCode != 0)
                {
                    throw new InvalidOperationException("The desktop did not exit cleanly under takeover.");
                }

                CheckGuardExit(guard, handle);
                baseline.WaitForRecovery();
                Emergency.Reserve(operations);
                Emergency.Release(operations);
                log.WriteLine("Verified clean shutdown under takeover, Explorer recovery and emergency shortcut release.");
            }

            /// <summary>Requires successful exit of the exact guard retained before the action.</summary>
            /// <param name="guard">Verified guard.</param>
            /// <param name="handle">Retained process handle.</param>
            /// <exception cref="InvalidOperationException">The packaged process returned an unexpected result.</exception>
            private static void CheckGuardExit(Process guard, SafeProcessHandle handle)
            {
                if (!guard.WaitForExit(WaitMilliseconds) || !GetExitCodeProcess(handle, out var code) || code != 0)
                {
                    throw new InvalidOperationException("The verified recovery guard did not exit successfully.");
                }
            }

            /// <summary>Starts a separate desktop command.</summary>
            /// <param name="command">Client arguments or desktop switch.</param>
            private static void RunPeer(string command)
            {
                using var peer = Process.Start(new ProcessStartInfo(Preview(Host), command) { UseShellExecute = false })!;
                CheckPeer(peer, command);
            }

            /// <summary>Checks completion of a short-lived desktop command.</summary>
            /// <param name="peer">Independent process.</param>
            /// <param name="command">Client arguments or desktop switch.</param>
            /// <exception cref="InvalidOperationException">The packaged process returned an unexpected result.</exception>
            private static void CheckPeer(Process peer, string command)
            {
                if (!peer.WaitForExit(WaitMilliseconds) || peer.WaitForExitStatus().ExitCode != 0)
                {
                    throw new InvalidOperationException($"Independent {command} failed.");
                }
            }

            /// <summary>Resolves a verified executable in the extracted preview.</summary>
            /// <param name="executable">Package filename.</param>
            /// <returns>Absolute path.</returns>
            [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
            private static string Preview(string executable) => Path.Combine(Environment.GetEnvironmentVariable("RUNNER_TEMP")!, "preview", executable);

            /// <summary>Waits for the live owner to reach the required state.</summary>
            /// <param name="host">Owned desktop.</param>
            /// <param name="expected">Required mode.</param>
            /// <exception cref="InvalidOperationException">The packaged process returned an unexpected result.</exception>
            /// <exception cref="TimeoutException">The process did not respond before the deadline.</exception>
            private static void WaitForHost(Process host, string expected)
            {
                const int StartupSeconds = 45;
                const int PollMilliseconds = 200;
                var start = Stopwatch.GetTimestamp();
                while (!host.HasExited && Stopwatch.GetElapsedTime(start) < TimeSpan.FromSeconds(StartupSeconds))
                {
                    var reply = Call([Status]);
                    if (reply == (0, Success, expected) && !host.HasExited)
                    {
                        return;
                    }

                    if (reply is not (1, Error, "timed_out" or "not_running") && !(expected == Revealed && reply == (0, Success, Takeover)))
                    {
                        throw new InvalidOperationException($"Unexpected startup reply {reply}.");
                    }

                    Thread.Sleep(PollMilliseconds);
                }

                throw new TimeoutException($"The live host did not reach {expected} mode.");
            }

            /// <summary>Checks all fields of a packaged command reply.</summary>
            /// <param name="code">Expected exit code.</param>
            /// <param name="status">Expected envelope.</param>
            /// <param name="value">Expected payload.</param>
            /// <param name="command">Client arguments or desktop switch.</param>
            /// <exception cref="InvalidOperationException">The packaged process returned an unexpected result.</exception>
            private static void Expect(int code, string status, string value, params string[] command)
            {
                var reply = Call(command);
                if (reply != (code, status, value))
                {
                    throw new InvalidOperationException($"{string.Join(' ', command)} returned {reply}, expected {(code, status, value)}.");
                }
            }

            /// <summary>Invokes the packaged client with a bounded wait.</summary>
            /// <param name="command">Client arguments or desktop switch.</param>
            /// <returns>Decoded client reply.</returns>
            /// <exception cref="TimeoutException">The process did not respond before the deadline.</exception>
            private static (int Exit, string Status, string Value) Call(string[] command)
            {
                var start = new ProcessStartInfo(Preview(Client)) { UseShellExecute = false, RedirectStandardOutput = true };
                foreach (var argument in command)
                {
                    start.ArgumentList.Add(argument);
                }

                start.ArgumentList.Add("--json");
                using var cli = Process.Start(start)!;

                // This probe requests only short status and acknowledgement replies.
                if (!cli.WaitForExit(WaitMilliseconds))
                {
                    cli.Kill();
                    throw new TimeoutException(command[0]);
                }

                using var json = JsonDocument.Parse(cli.StandardOutput.ReadToEnd());
                var root = json.RootElement;
                var status = root.GetProperty(Status).GetString()!;
                var value = status == Error ? root.GetProperty(Error).GetProperty("code") : root.GetProperty("result");
                return (cli.WaitForExitStatus().ExitCode, status, value.GetString()!);
            }
        }

        /// <summary>Holds only the packaged test host's window thread while its independent guard runs.</summary>
        internal static partial class StalledDesktop
        {
            /// <summary>Revalidates the surface, process and thread before interrupting the test host.</summary>
            /// <param name="host">Retained packaged process.</param>
            /// <param name="bar">Primary desktop surface.</param>
            /// <param name="guard">Verified child process.</param>
            /// <param name="baseline">Original taskbars.</param>
            /// <param name="operations">Session validation and visibility checks.</param>
            /// <param name="kind">Recovery trigger during the stall.</param>
            /// <returns>Observed recovery latency, withdrawal and guard status while stalled.</returns>
            /// <exception cref="InvalidOperationException">An identity or suspension invariant failed.</exception>
            internal static (TimeSpan Elapsed, bool Withdrawn, uint Code) Observe(
                Process host,
                nint bar,
                Process guard,
                RecoveryProbe baseline,
                GuardOperations operations,
                StallKind kind)
            {
                const uint QueryAndSuspend = 0x0802;
                var handle = guard.SafeHandle;
                var id = WindowThread(host, bar, operations);
                using var thread = NativeMethods.OpenThread(QueryAndSuspend, 0, id);
                VerifyIdentity(thread, host, guard, bar, id);
                uint resumed;
                (TimeSpan Elapsed, bool Withdrawn, uint Code) result;
                var previous = NativeMethods.SuspendThread(thread);
                if (previous == uint.MaxValue)
                {
                    throw new InvalidOperationException("Could not pause the test window thread.");
                }

                try
                {
                    if (previous != 0)
                    {
                        throw new InvalidOperationException("The test window thread was already suspended.");
                    }

                    var start = Stopwatch.GetTimestamp();
                    Trigger(guard, kind);

                    baseline.WaitForRecovery();
                    var elapsed = Stopwatch.GetElapsedTime(start);
                    var code = GuardResult(guard, handle, elapsed, kind);
                    var withdrawn = operations.HostWithdrawn(bar, host.Id);
                    if (host.HasExited || !operations.ValidateOwner(host.Id, bar) || (kind == StallKind.GuardLoss ? code == 0 : code != (withdrawn ? 0U : 1U)))
                    {
                        throw new InvalidOperationException($"Stalled host withdrawal={withdrawn} does not match guard exit {code}.");
                    }

                    RequireTaskbarAccess(baseline, host.Id);
                    baseline.RequireWorkArea(false);
                    result = (elapsed, withdrawn, code);
                }
                finally
                {
                    resumed = NativeMethods.ResumeThread(thread);
                }

                if (resumed != 1)
                {
                    throw new InvalidOperationException("The test thread suspension count changed unexpectedly.");
                }

                return result;
            }

            /// <summary>Resolves the active desktop surface in the test session.</summary>
            /// <param name="host">Test host.</param>
            /// <param name="bar">Primary surface.</param>
            /// <param name="operations">Session validation and visibility checks.</param>
            /// <returns>Verified thread identifier.</returns>
            /// <exception cref="InvalidOperationException">The surface is missing or unrelated.</exception>
            private static uint WindowThread(Process host, nint bar, GuardOperations operations)
            {
                var id = NativeMethods.GetWindowThreadProcessId(bar, out var owner);
                if (id == 0 || owner != host.Id || !operations.ValidateOwner(host.Id, bar) || operations.HostWithdrawn(bar, host.Id))
                {
                    throw new InvalidOperationException("No active shell surface for the test host.");
                }

                return id;
            }

            /// <summary>Checks the thread handle and current window owner immediately before pausing.</summary>
            /// <param name="thread">Retained UI thread.</param>
            /// <param name="host">Test host.</param>
            /// <param name="guard">Verified child process.</param>
            /// <param name="bar">Primary surface.</param>
            /// <param name="id">Captured thread identifier.</param>
            /// <exception cref="InvalidOperationException">The thread or process identity changed.</exception>
            private static void VerifyIdentity(SafeWaitHandle thread, Process host, Process guard, nint bar, uint id)
            {
                var owner = (uint)host.Id;
                if (thread.IsInvalid || NativeMethods.GetProcessIdOfThread(thread) != owner || host.HasExited || guard.HasExited
                    || NativeMethods.GetWindowThreadProcessId(bar, out var current) != id || current != owner)
                {
                    throw new InvalidOperationException("The test window thread changed before the stall.");
                }
            }

            /// <summary>Requires the real Explorer taskbars to stack above every visible frozen host window.</summary>
            /// <param name="baseline">Original taskbar identities.</param>
            /// <param name="process">Suspended desktop process.</param>
            /// <exception cref="TimeoutException">A frozen surface remains above Explorer.</exception>
            private static void RequireTaskbarAccess(RecoveryProbe baseline, int process)
            {
                const int PlacementMilliseconds = 2000;
                const int PollMilliseconds = 25;
                var start = Stopwatch.GetTimestamp();
                do
                {
                    if (baseline.OriginalVisibility(true) && baseline._original.TrueForAll(item => AboveHost((nint)item.Handle, process)))
                    {
                        return;
                    }

                    Thread.Sleep(PollMilliseconds);
                }
                while (Stopwatch.GetElapsedTime(start).TotalMilliseconds < PlacementMilliseconds);

                throw new TimeoutException("A frozen VeyloraRx surface still precedes Explorer in the window stack.");
            }

            /// <summary>Walks toward the front with a bound in case the window list is changing.</summary>
            /// <param name="taskbar">Original Explorer taskbar.</param>
            /// <param name="process">Suspended desktop process.</param>
            /// <returns>Whether the front was reached without encountering a visible host window.</returns>
            private static bool AboveHost(nint taskbar, int process)
            {
                const int MaxWindows = 4096;
                const uint Previous = 3;
                var window = taskbar;
                for (var count = 0; count < MaxWindows; count++)
                {
                    window = NativeMethods.GetWindow(window, Previous);
                    if (window == 0)
                    {
                        return true;
                    }

                    _ = NativeMethods.GetWindowThreadProcessId(window, out var owner);
                    if (owner == process && Visible(window))
                    {
                        return false;
                    }
                }

                return false;
            }

            /// <summary>Interrupts the verified test guard or waits for watchdog expiry.</summary>
            /// <param name="guard">Retained guard child.</param>
            /// <param name="kind">Recovery trigger during the stall.</param>
            private static void Trigger(Process guard, StallKind kind)
            {
                if (kind == StallKind.GuardLoss)
                {
                    guard.Kill();
                }
                else if (kind == StallKind.Shortcut)
                {
                    Emergency.Press();
                }
            }

            /// <summary>Distinguishes immediate emergency input from the three-probe watchdog.</summary>
            /// <param name="guard">Verified child process.</param>
            /// <param name="handle">Guard handle retained before the stall.</param>
            /// <param name="elapsed">Taskbar visibility and journal retirement time.</param>
            /// <param name="kind">Recovery trigger during the stall.</param>
            /// <returns>Exit status recorded before resuming the UI.</returns>
            /// <exception cref="TimeoutException">Recovery followed the wrong path or the guard failed to finish.</exception>
            private static uint GuardResult(Process guard, SafeProcessHandle handle, TimeSpan elapsed, StallKind kind)
            {
                // Three failed probes require at least two full 1.5-second intervals.
                const int MinimumWatchdogMilliseconds = 3000;
                const int GuardExitMilliseconds = 5000;
                if ((kind != StallKind.GuardLoss && (kind == StallKind.Shortcut) != (elapsed.TotalMilliseconds < MinimumWatchdogMilliseconds))
                    || !guard.WaitForExit(GuardExitMilliseconds) || !GetExitCodeProcess(handle, out var code))
                {
                    throw new TimeoutException($"Stalled recovery failed for trigger={kind} after {elapsed.TotalMilliseconds:F0} ms.");
                }

                return code;
            }

            /// <summary>Thread identity and lifetime operations on the disposable runner.</summary>
            private static partial class NativeMethods
            {
                /// <summary>Reads a neighboring window without messaging the blocked owner.</summary>
                /// <param name="window">Current window.</param>
                /// <param name="command">Requested relationship.</param>
                /// <returns>Adjacent handle or zero.</returns>
                [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
                [LibraryImport("user32.dll")]
                internal static partial nint GetWindow(nint window, uint command);

                /// <summary>Looks up the owner of the desktop surface.</summary>
                /// <param name="window">Primary bar.</param>
                /// <param name="process">Owning process.</param>
                /// <returns>Owning thread identifier.</returns>
                [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
                [LibraryImport("user32.dll")]
                internal static partial uint GetWindowThreadProcessId(nint window, out uint process);

                /// <summary>Retains a non-inheritable handle to the verified thread.</summary>
                /// <param name="access">Requested rights.</param>
                /// <param name="inherit">Zero for non-inheritable.</param>
                /// <param name="thread">Window thread identifier.</param>
                /// <returns>Owned thread handle.</returns>
                [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
                [LibraryImport("kernel32.dll")]
                internal static partial SafeWaitHandle OpenThread(uint access, int inherit, uint thread);

                /// <summary>Confirms that a retained thread belongs to the packaged host.</summary>
                /// <param name="thread">Retained thread.</param>
                /// <returns>Owning process identifier.</returns>
                [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
                [LibraryImport("kernel32.dll")]
                internal static partial uint GetProcessIdOfThread(SafeWaitHandle thread);

                /// <summary>Pauses the test message pump.</summary>
                /// <param name="thread">Verified UI thread.</param>
                /// <returns>Previous suspension count.</returns>
                [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
                [LibraryImport("kernel32.dll")]
                internal static partial uint SuspendThread(SafeWaitHandle thread);

                /// <summary>Undoes exactly one successful pause.</summary>
                /// <param name="thread">Original retained UI thread.</param>
                /// <returns>Previous suspension count.</returns>
                [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
                [LibraryImport("kernel32.dll")]
                internal static partial uint ResumeThread(SafeWaitHandle thread);
            }
        }

        /// <summary>Exercises the actual global shortcut only on the isolated runner desktop.</summary>
        internal static partial class Emergency
        {
            /// <summary>Reserved thread hotkey identifier for this probe.</summary>
            private const int Identifier = 95;

            /// <summary>Ctrl and Shift without autorepeat.</summary>
            private const uint Modifiers = 0x4006;

            /// <summary>F11 virtual key.</summary>
            private const byte FunctionKey = 0x7A;

            /// <summary>Win64 INPUT record size.</summary>
            private const int RecordSize = 40;

            /// <summary>Reserves the recovery chord on this thread.</summary>
            /// <param name="operations">Windows hotkey operations.</param>
            /// <exception cref="InvalidOperationException">The chord is already owned.</exception>
            internal static void Reserve(GuardOperations operations)
            {
                if (!operations.RegisterHotKey(0, Identifier, Modifiers, FunctionKey))
                {
                    throw new InvalidOperationException("Ctrl+Shift+F11 was not available to the probe.");
                }
            }

            /// <summary>Releases only the probe's thread registration.</summary>
            /// <param name="operations">Windows hotkey operations.</param>
            /// <exception cref="InvalidOperationException">The registration was lost.</exception>
            internal static void Release(GuardOperations operations)
            {
                if (!operations.UnregisterHotKey(0, Identifier))
                {
                    throw new InvalidOperationException("Could not release the probe's shortcut.");
                }
            }

            /// <summary>Checks for conflicting modifiers before sending one complete press and release.</summary>
            /// <exception cref="InvalidOperationException">The desktop cannot accept the emergency chord.</exception>
            internal static unsafe void Press()
            {
                const byte Control = 0x11;
                const byte Shift = 0x10;
                const byte Alt = 0x12;
                const byte LeftWindows = 0x5B;
                const byte RightWindows = 0x5C;
                const int Keyboard = 1;
                const int KeyOffset = 8;
                const int FlagsOffset = 12;
                const byte KeyUp = 2;
                const int Presses = 3;
                ReadOnlySpan<byte> check = [Control, Shift, FunctionKey, Alt, LeftWindows, RightWindows];
                foreach (var key in check)
                {
                    if (NativeMethods.GetAsyncKeyState(key) < 0)
                    {
                        throw new InvalidOperationException("Emergency probe requires an idle keyboard.");
                    }
                }

                ReadOnlySpan<byte> keys = [Control, Shift, FunctionKey, FunctionKey, Shift, Control];
                Span<byte> records = stackalloc byte[RecordSize * (Presses + Presses)];
                records.Clear();
                for (var i = 0; i < keys.Length; i++)
                {
                    var record = records.Slice(i * RecordSize, RecordSize);
                    record[0] = Keyboard;
                    record[KeyOffset] = keys[i];
                    record[FlagsOffset] = i < Presses ? (byte)0 : KeyUp;
                }

                fixed (byte* input = records)
                {
                    if (NativeMethods.SendInput((uint)keys.Length, input, RecordSize) != keys.Length)
                    {
                        _ = NativeMethods.SendInput(Presses, input + (Presses * RecordSize), RecordSize);
                        throw new InvalidOperationException("Windows did not accept the complete recovery shortcut.");
                    }
                }
            }

            /// <summary>Checks the visible controls belong to the retained packaged host.</summary>
            /// <param name="host">Owned desktop process.</param>
            /// <param name="operations">Owner and session validator.</param>
            /// <exception cref="InvalidOperationException">The recovery surface is missing or belongs to a different host.</exception>
            internal static void CheckControls(Process host, GuardOperations operations)
            {
                const string Button = "Button";
                var surface = FindWindow(0, 0, SurfaceClass, "Windows controls");
                var resume = FindWindow(surface, 0, Button, "Resume VeyloraRx");
                var quit = FindWindow(surface, 0, Button, "Quit");
                if (host.HasExited || !operations.ValidateOwner(host.Id, surface) || !Visible(surface)
                    || !operations.ValidateOwner(host.Id, resume) || !Visible(resume)
                    || !operations.ValidateOwner(host.Id, quit) || !Visible(quit))
                {
                    throw new InvalidOperationException("The packaged Resume and Quit controls were not visible.");
                }
            }

            /// <summary>Windows input boundaries.</summary>
            private static partial class NativeMethods
            {
                /// <summary>Checks the high bit for a held key.</summary>
                /// <param name="key">Virtual key.</param>
                /// <returns>Asynchronous key state.</returns>
                [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
                [LibraryImport("user32.dll")]
                internal static partial short GetAsyncKeyState(int key);

                /// <summary>Inserts keyboard records into the disposable session.</summary>
                /// <param name="count">Number of records.</param>
                /// <param name="input">Zero-initialized Win64 keyboard records.</param>
                /// <param name="size">Size of one INPUT.</param>
                /// <returns>Accepted record count.</returns>
                [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
                [LibraryImport("user32.dll")]
                internal static unsafe partial uint SendInput(uint count, byte* input, int size);
            }
        }

        /// <summary>Restricts guard failure injection to one verified child of the hosted probe's packaged desktop.</summary>
        internal static partial class GuardChild
        {
            /// <summary>Captures a process handle before checking its parent, lifetime, image and session.</summary>
            /// <param name="host">Live host created by the probe.</param>
            /// <param name="image">Full packaged executable path.</param>
            /// <returns>The only eligible live child with its process handle retained.</returns>
            /// <exception cref="InvalidOperationException">The child is missing, ambiguous or no longer alive.</exception>
            internal static Process Open(Process host, string image)
            {
                var candidates = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(image));
                Process? selected = null;
                try
                {
                    selected = SelectChild(candidates, host, image);
                    return selected;
                }
                finally
                {
                    foreach (var candidate in candidates)
                    {
                        if (!ReferenceEquals(candidate, selected))
                        {
                            candidate.Dispose();
                        }
                    }
                }
            }

            /// <summary>Rejects missing or ambiguous candidate sets before returning the guard.</summary>
            /// <param name="candidates">Processes with the expected name.</param>
            /// <param name="host">Live packaged desktop.</param>
            /// <param name="image">Expected executable path.</param>
            /// <returns>One live guard.</returns>
            /// <exception cref="InvalidOperationException">The guard could not be identified uniquely.</exception>
            private static Process SelectChild(Process[] candidates, Process host, string image)
            {
                Process? selected = null;
                foreach (var candidate in candidates)
                {
                    if (candidate.Id == host.Id || candidate.SessionId != host.SessionId || !IsChild(candidate, host, image))
                    {
                        continue;
                    }

                    if (selected is not null)
                    {
                        throw new InvalidOperationException("Multiple packaged children of the test host.");
                    }

                    selected = candidate;
                }

                if (selected is null || selected.HasExited || host.HasExited)
                {
                    throw new InvalidOperationException("No live independent guard for the packaged host.");
                }

                return selected;
            }

            /// <summary>Retains a handle before validating process identity.</summary>
            /// <param name="candidate">Process to check.</param>
            /// <param name="host">Packaged desktop.</param>
            /// <param name="image">Verified executable path.</param>
            /// <returns>Whether the host created the packaged process.</returns>
            private static bool IsChild(Process candidate, Process host, string image)
            {
                _ = candidate.SafeHandle;
                return candidate.StartTime >= host.StartTime && string.Equals(candidate.MainModule?.FileName, image, StringComparison.OrdinalIgnoreCase)
                    && CreatedBy(candidate.Id, host.Id);
            }

            /// <summary>Checks the parent recorded by Windows while both process handles are retained.</summary>
            /// <param name="child">Guard candidate.</param>
            /// <param name="parent">Test host.</param>
            /// <returns>Whether the process snapshot confirms the relationship.</returns>
            private static bool CreatedBy(int child, int parent)
            {
                const uint Processes = 2;
                using var snapshot = CreateToolhelp32Snapshot(Processes, 0);
                var entry = new ProcessEntry { Size = (uint)Marshal.SizeOf<ProcessEntry>() };
                if (snapshot.IsInvalid || !Process32First(snapshot, ref entry))
                {
                    return false;
                }

                do
                {
                    if (entry.Id == child)
                    {
                        return entry.Parent == parent;
                    }
                }
                while (Process32Next(snapshot, ref entry));

                return false;
            }

            /// <summary>Opens a read-only process snapshot.</summary>
            /// <param name="flags">Snapshot contents.</param>
            /// <param name="process">Ignored for a process list.</param>
            /// <returns>Owned snapshot handle.</returns>
            [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
            [LibraryImport("kernel32.dll")]
            private static partial SafeFileHandle CreateToolhelp32Snapshot(uint flags, uint process);

            /// <summary>Reads the first process record.</summary>
            /// <param name="snapshot">Process list.</param>
            /// <param name="entry">Sized output record.</param>
            /// <returns>Whether the record is available.</returns>
            [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
            [LibraryImport("kernel32.dll", EntryPoint = "Process32FirstW")]
            [return: MarshalAs(UnmanagedType.Bool)]
            private static partial bool Process32First(SafeFileHandle snapshot, ref ProcessEntry entry);

            /// <summary>Reads the next process record.</summary>
            /// <param name="snapshot">Process list.</param>
            /// <param name="entry">Sized output record.</param>
            /// <returns>Whether the record is available.</returns>
            [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
            [LibraryImport("kernel32.dll", EntryPoint = "Process32NextW")]
            [return: MarshalAs(UnmanagedType.Bool)]
            private static partial bool Process32Next(SafeFileHandle snapshot, ref ProcessEntry entry);

            /// <summary>Selected fields in the complete Windows x64 PROCESSENTRY32W buffer.</summary>
            [StructLayout(LayoutKind.Explicit, Size = 568)]
            private readonly struct ProcessEntry
            {
                /// <summary>Gets the native record size in bytes.</summary>
                [field: FieldOffset(0)]
                internal uint Size { get; init; }

                /// <summary>Gets the process identifier.</summary>
                [field: FieldOffset(8)]
                internal uint Id { get; init; }

                /// <summary>Gets the creating process identifier.</summary>
                [field: FieldOffset(32)]
                internal uint Parent { get; init; }
            }
        }
    }
}
