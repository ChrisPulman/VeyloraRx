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
using VeyloraRx.Recovery;
using VeyloraRx.Tools;

const string Safe = "--safe";

const string Repair = "--restore";

const string Takeover = "takeover";

const string Revealed = "revealed";

const string Resume = "resume";

const int WaitMilliseconds = 15_000;

const string Client = "VeyloraRxCtl.exe";

const string Host = "VeyloraRx.exe";

const string Product = "VeyloraRx";

const string Status = "status";

const string Error = "error";

const string Success = "ok";

var output = Console.Out;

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

VerifyTakeover();

VerifyColdRepair(output);

void VerifyTakeover()
{
    var baseline = RecoveryProbe.Capture();
    using var host = Process.Start(new ProcessStartInfo(Preview(Host)) { UseShellExecute = false })!;
    try
    {
        WaitForHost(host, Takeover);
        baseline.CheckHidden(host);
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
        using var guard = RecoveryProbe.GuardChild.Open(host, Preview(Host));

        // An enumerated Process can otherwise reopen by PID after the short-lived guard exits.
        var guardHandle = guard.SafeHandle;
        var start = Stopwatch.GetTimestamp();
        host.Kill();
        if (!host.WaitForExit(WaitMilliseconds) || !guard.WaitForExit(WaitMilliseconds)
            || !RecoveryProbe.GetExitCodeProcess(guardHandle, out var exitCode) || exitCode != 0)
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

static void VerifyGuardLoss(Process host, RecoveryProbe baseline, TextWriter log)
{
    const int HealthIntervalMilliseconds = 1200;
    using var guard = RecoveryProbe.GuardChild.Open(host, Preview(Host));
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

static void VerifyColdRepair(TextWriter log)
{
    var baseline = RecoveryProbe.Capture();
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
        using var peer = RecoveryProbe.InterruptStartup(host, barrier, new(Preview(Host), Repair) { UseShellExecute = false });
        CheckPeer(peer, Repair);
        WaitForHost(host, Revealed);
        baseline.WaitForRecovery();
        log.WriteLine("Verified independent Reveal during packaged startup.");

        Expect(0, Success, Resume, Resume);
        Expect(0, Success, Takeover, Status);
        using var guard = RecoveryProbe.GuardChild.Open(host, Preview(Host));
        baseline.CheckHidden(host);
        var journal = File.ReadAllBytes(path);
        RecoveryProbe.StopPair(host, guard, barrier);
        if (!baseline.OriginalVisibility(false) || !journal.AsSpan().SequenceEqual(File.ReadAllBytes(path)))
        {
            throw new InvalidOperationException("Expected both peers gone with an intact orphaned transaction.");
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

static void RunPeer(string command)
{
    using var peer = Process.Start(new ProcessStartInfo(Preview(Host), command) { UseShellExecute = false })!;
    CheckPeer(peer, command);
}

static void CheckPeer(Process peer, string command)
{
    if (!peer.WaitForExit(WaitMilliseconds) || peer.WaitForExitStatus().ExitCode != 0)
    {
        throw new InvalidOperationException($"Independent {command} failed.");
    }
}

static string Preview(string executable) => Path.Combine(Environment.GetEnvironmentVariable("RUNNER_TEMP")!, "preview", executable);

static void WaitForHost(Process host, string expected)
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

static void Expect(int code, string status, string value, params string[] command)
{
    var reply = Call(command);
    if (reply != (code, status, value))
    {
        throw new InvalidOperationException($"{string.Join(' ', command)} returned {reply}, expected {(code, status, value)}.");
    }
}

static (int Exit, string Status, string Value) Call(string[] command)
{
    var start = new ProcessStartInfo(Preview(Client)) { UseShellExecute = false, RedirectStandardOutput = true };
    foreach (var argument in command)
    {
        start.ArgumentList.Add(argument);
    }

    start.ArgumentList.Add("--json");
    using var cli = Process.Start(start)!;
    var output = cli.StandardOutput.ReadToEndAsync();
    if (!cli.WaitForExit(WaitMilliseconds))
    {
        cli.Kill();
        throw new TimeoutException(command[0]);
    }

    using var json = JsonDocument.Parse(output.GetAwaiter().GetResult());
    var root = json.RootElement;
    var status = root.GetProperty(Status).GetString()!;
    var value = status == Error ? root.GetProperty(Error).GetProperty("code") : root.GetProperty("result");
    return (cli.WaitForExitStatus().ExitCode, status, value.GetString()!);
}

namespace VeyloraRx.Tools
{
    /// <summary>Reads the original taskbar handles without posting any visibility changes.</summary>
    [DebuggerDisplay("{Count} original taskbars")]
    internal sealed partial class RecoveryProbe
    {
        /// <summary>Taskbars that were visible before the packaged host started.</summary>
        private readonly List<RecoveryWindowIdentity> _original = [];

        /// <summary>Checks class, shell ownership and process lifetime.</summary>
        private readonly WindowsRecoveryJournalPlatform _platform = new();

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
