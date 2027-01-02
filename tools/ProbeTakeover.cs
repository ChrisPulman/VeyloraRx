// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:project ../src/VeyloraRx.Recovery/VeyloraRx.Recovery.csproj
#:property TargetFramework=net11.0-windows

using System.Diagnostics;
using System.Runtime.InteropServices;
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

if (args is not ["--verify-takeover"] || Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true"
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

void VerifyTakeover()
{
    var baseline = TaskbarObservation.Capture();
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

        // Retain the exact child handle. Never terminate the process tree or Explorer.
        using var guard = FindGuard(host);

        // An enumerated Process can otherwise reopen by PID after the short-lived guard exits.
        var guardHandle = guard.SafeHandle;
        var start = Stopwatch.GetTimestamp();
        host.Kill();
        if (!host.WaitForExit(WaitMilliseconds) || !guard.WaitForExit(WaitMilliseconds)
            || !TaskbarObservation.GetExitCodeProcess(guardHandle, out var exitCode) || exitCode != 0)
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

static Process FindGuard(Process host)
{
    foreach (var candidate in Process.GetProcessesByName(Product))
    {
        if (candidate.Id != host.Id && candidate.SessionId == host.SessionId
            && candidate.StartTime >= host.StartTime
            && string.Equals(candidate.MainModule?.FileName, Preview(Host), StringComparison.OrdinalIgnoreCase))
        {
            return candidate;
        }

        candidate.Dispose();
    }

    throw new InvalidOperationException("No independent guard was running for the packaged host.");
}

static void RunPeer(string command)
{
    using var peer = Process.Start(new ProcessStartInfo(Preview(Host), command) { UseShellExecute = false })!;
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

        if (reply is not (1, Error, "timed_out" or "not_running"))
        {
            throw new InvalidOperationException($"Unexpected startup reply {reply}.");
        }

        Thread.Sleep(PollMilliseconds);
    }

    throw new TimeoutException($"Startup in {expected} mode failed.");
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
    internal sealed partial class TaskbarObservation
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
        internal static TaskbarObservation Capture()
        {
            var baseline = new TaskbarObservation();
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

        /// <summary>Checks the same handles and Explorer lifetime across each transition.</summary>
        /// <param name="expected">Required visibility.</param>
        /// <returns>Whether all original taskbars match.</returns>
        private bool OriginalVisibility(bool expected)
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
    }
}
