// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Diagnostics;
using System.IO.MemoryMappedFiles;

namespace VeyloraRx.Recovery.Tests;

/// <summary>Runs real host orchestration with real named kernel objects and simulated native surfaces.</summary>
[DebuggerDisplay("{Count} fake taskbars")]
internal sealed class RecoveryScenario : IDisposable
{
    /// <summary>Identifies the simulated Explorer process.</summary>
    private const int ExplorerProcess = 2;

    /// <summary>Remembers this test guard's release event.</summary>
    private string? _releaseName;

    /// <summary>Initializes a new instance of the <see cref="RecoveryScenario"/> class.</summary>
    public RecoveryScenario()
    {
        Journal = new(Path);
        Operations = new()
        {
            ShellWindow = static () => 1,
            PrimaryVisible = () => PrimaryVisible,
            Delay = _ => OnDelay?.Invoke(),
            Owner = static () => new(1, 1, 0),
            Capture = handle => new(handle.ToInt64(), new(ExplorerProcess, 1, 0), SecondaryOnly),
            StartProcess = Start,
            ProcessAlive = _ => Alive,
            WaitForExit = (_, _) => PreviousExited,
            WaitForReady = ready => Ready && ready.WaitOne(0),
            ReleaseGuard = release =>
            {
                BeforeRelease?.Invoke();
                RecoveryNativeOperations.Default.ReleaseGuard(release);
            },
            HostWithdrawn = (_, _) => Withdrawn,
            RaiseTaskbar = Raised.Add,
            RemoveReservations = (host, process) => OnRemoval?.Invoke(host, process),
            HideHost = _ => Withdrawals++,
            RestoreTaskbars = _ =>
            {
                Fallbacks++;
                OnFallback?.Invoke();
                return true;
            },
        };
        Platform = new(Journal, JournalPlatform, Operations);
    }

    /// <summary>Gets the Explorer windows brought forward by the exit worker.</summary>
    public List<nint> Raised { get; } = [];

    /// <summary>Gets or sets whether every strip has already hidden.</summary>
    public bool Withdrawn { get; set; } = true;

    /// <summary>Gets or sets the synchronous fallback for an unresponsive desktop.</summary>
    public Action<nint, int>? OnRemoval { get; set; }

    /// <summary>Gets the explicitly owned test journal path.</summary>
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"VeyloraRx.Scenario.{Guid.NewGuid():N}.journal");

    /// <summary>Gets the real durable journal.</summary>
    public RecoveryJournal Journal { get; }

    /// <summary>Gets the fake OS lifetime and visibility adapter.</summary>
    public FakeJournalPlatform JournalPlatform { get; } = new();

    /// <summary>Gets the native boundary composition.</summary>
    public RecoveryNativeOperations Operations { get; }

    /// <summary>Gets the real host recovery orchestrator.</summary>
    public WindowsRecoveryPlatform Platform { get; }

    /// <summary>Gets the process object associated with the most recent guard handshake.</summary>
    public Process? Guard { get; private set; }

    /// <summary>Gets or sets guard process survival.</summary>
    public bool Alive { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether the verified Windows primary is visible.</summary>
    public bool PrimaryVisible { get; set; } = true;

    /// <summary>Gets a value indicating whether the original snapshot contained only secondary taskbars.</summary>
    public bool SecondaryOnly { get; init; }

    /// <summary>Gets or sets a deterministic simulated Explorer polling step.</summary>
    public Action? OnDelay { get; set; }

    /// <summary>Gets or sets readiness acknowledgement delivery.</summary>
    public bool Ready { get; set; } = true;

    /// <summary>Gets or sets whether a prior guard may be replaced.</summary>
    public bool PreviousExited { get; set; } = true;

    /// <summary>Gets or sets the bounded mapped snapshot count.</summary>
    public int Count { get; set; } = 1;

    /// <summary>Gets the optional action just before the guard acknowledges startup.</summary>
    public Action? BeforeReady { get; init; }

    /// <summary>Gets or sets whether native process creation fails.</summary>
    public bool NullProcess { get; set; }

    /// <summary>Gets or sets an injected failure before signalling the guard.</summary>
    public Action? BeforeRelease { get; set; }

    /// <summary>Gets host-withdrawal calls.</summary>
    public int Withdrawals { get; private set; }

    /// <summary>Gets or sets an injected failure during emergency visibility repair.</summary>
    public Action? OnFallback { get; set; }

    /// <summary>Gets fallback recovery attempts.</summary>
    public int Fallbacks { get; private set; }

    /// <summary>Gets the cumulative number of full Explorer identity checks.</summary>
    public int IdentityChecks => JournalPlatform.IdentityChecks;

    /// <summary>Disposes only owned process handles, named kernel handles and test files.</summary>
    public void Dispose()
    {
        try
        {
            Platform.Dispose();
        }
        finally
        {
            File.Delete(Path);
            File.Delete($"{Path}.pending");
        }
    }

    /// <summary>Revokes the real named handshake event without touching the desktop.</summary>
    internal void Revoke()
    {
        using var release = EventWaitHandle.OpenExisting(_releaseName!);
        _ = release.Set();
    }

    /// <summary>Acts as a guard peer using actual named memory and event handles.</summary>
    /// <param name="start">The real same-executable guard invocation.</param>
    /// <returns>An owned handle to the live test process, or null for launch failure.</returns>
    private Process? Start(ProcessStartInfo start)
    {
        var token = start.ArgumentList[start.ArgumentList.Count - 1];
        _releaseName = $"Local\\VeyloraRx.Release.{token}";
        using var snapshot = MemoryMappedFile.OpenExisting($"Local\\VeyloraRx.Snapshot.{token}");
        using var view = new GuardSnapshot(snapshot, Operations.Owner());
        var identities = new RecoveryWindowIdentity[Count];
        for (var index = 0; index < Count; index++)
        {
            identities[index] = Operations.Capture(index + 1);
        }

        _ = view.Publish(identities);
        using var ready = EventWaitHandle.OpenExisting($"Local\\VeyloraRx.Ready.{token}");
        BeforeReady?.Invoke();
        _ = ready.Set();
        Guard = NullProcess ? null : Process.GetCurrentProcess();
        return Guard;
    }
}
