// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.ComponentModel;
using System.Diagnostics;

namespace VeyloraRx.Recovery.Tests;

/// <summary>Verifies emergency recovery is independent of optional probes and process startup.</summary>
public sealed class UrgentRecoveryTests
{
    /// <summary>Second captured handle in the two-display fixture.</summary>
    private const int Secondary = 2;

    /// <summary>Signals recovery during owner or taskbar lookup, after the initial wait has timed out.</summary>
    /// <param name="hotkey">Use the private queue instead of an independent repair event.</param>
    /// <param name="after">Number of taskbar lookups completed when the request arrives.</param>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    [Arguments(true, 0)]
    [Arguments(false, 0)]
    [Arguments(true, 1)]
    [Arguments(false, 1)]
    [Arguments(true, Secondary)]
    [Arguments(false, Secondary)]
    public async Task EmergencyDuringIdentityCheckSkipsProbe(bool hotkey, int after)
    {
        using var owner = Process.GetCurrentProcess();
        using var release = new ManualResetEvent(false);
        using var request = new ManualResetEvent(false);
        var pending = false;
        var probes = 0;
        var posts = 0;
        long now = 0;
        var lookup = -1;
        void Signal()
        {
            lookup++;
            if (lookup != after)
            {
                return;
            }

            if (hotkey)
            {
                pending = true;
            }
            else
            {
                _ = request.Set();
            }
        }

        var platform = new FakeJournalPlatform { OnMatch = Signal };
        var operations = new GuardOperations
        {
            JournalPlatform = platform,
            ValidateOwner = (_, _) =>
            {
                Signal();
                return true;
            },
            Milliseconds = () => now,
            WaitForSignal = (_, _, _, timeout) =>
            {
                now += timeout;
                return probes == 0 ? RecoveryConstants.WaitTimeout : 0U;
            },
            EmergencyRequested = () => pending,
            Responds = _ => Interlocked.Increment(ref probes) > 0,
            PostMessage = (_, _, _, _) => Interlocked.Increment(ref posts) > 0,
        };
        RecoveryWindowIdentity[] windows = [new(1, new(1, 1, 0), false), new(Secondary, new(1, 1, 0), true)];
        var retry = RecoveryGuard.Observe(owner.SafeHandle, release, (owner.Id, 1, 0x8001), operations, request, windows);
        await Assert.That(retry).IsTrue();
        await Assert.That(platform.IdentityChecks).IsEqualTo(after);
        await Assert.That(probes).IsEqualTo(0);
        await Assert.That(posts).IsEqualTo(1);
    }

    /// <summary>Checks a pending emergency skips even a due synchronous UI responsiveness probe.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task EmergencyBeatsHealthProbe()
    {
        const int HostMessage = 0x8002;
        long now = 0;
        var probes = 0;
        var posts = 0;
        using var owner = Process.GetCurrentProcess();
        using var release = new ManualResetEvent(false);
        var operations = new GuardOperations
        {
            ValidateOwner = static (_, _) => true,
            Milliseconds = () => now,
            WaitForSignal = (_, _, _, timeout) =>
            {
                now += timeout;
                return RecoveryConstants.WaitTimeout;
            },
            EmergencyRequested = static () => true,
            Responds = _ => Interlocked.Increment(ref probes) > 0,
            PostMessage = (_, _, _, _) => Interlocked.Increment(ref posts) > 0,
        };
        using var request = new ManualResetEvent(false);
        var retry = RecoveryGuard.Observe(owner.SafeHandle, release, (owner.Id, 1, HostMessage), operations, request);
        await Assert.That(retry).IsTrue();
        await Assert.That(posts).IsEqualTo(1);
        await Assert.That(probes).IsEqualTo(0);
    }

    /// <summary>Verifies frequent queue wakes neither advance nor starve the health deadline.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Observe_MessageTraffic_ProbesOnElapsedTimeOnly()
    {
        const int Interval = RecoveryConstants.ProbeMilliseconds;
        const int Step = Interval / 2;
        const int FailedProbes = 3;
        long now = 0;
        var posts = 0;
        var times = new List<long>();
        var waits = new List<uint>();
        using var owner = Process.GetCurrentProcess();
        using var release = new ManualResetEvent(false);
        using var request = new ManualResetEvent(false);
        var operations = new GuardOperations
        {
            ValidateOwner = static (_, _) => true,
            Milliseconds = () => now,
            WaitForSignal = (_, _, _, milliseconds) =>
            {
                waits.Add(milliseconds);
                now += Step;
                return RecoveryConstants.GuardHandles;
            },
            Responds = _ =>
            {
                times.Add(now);
                return false;
            },
            EmergencyRequested = static () => false,
            PostMessage = (_, _, _, _) => Interlocked.Increment(ref posts) > 0,
        };
        var retry = RecoveryGuard.Observe(owner.SafeHandle, release, (owner.Id, 1, 0x8001), operations, request);
        await Assert.That(waits.SequenceEqual<uint>([Interval, Step, Interval, Step, Interval, Step])).IsTrue();
        await Assert.That(times.SequenceEqual([Interval, Interval + Interval, Interval * FailedProbes])).IsTrue();
        await Assert.That(retry).IsTrue();
        await Assert.That(posts).IsEqualTo(1);
    }

    /// <summary>Checks wait failure still releases the hotkey and replays the journal.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Wait_Failure_ReplaysBeforeReportingFailure()
    {
        using var scenario = new GuardScenario { ExitSignal = uint.MaxValue };
        var owner = new RecoveryOwner(1, 1, 0);
        await Assert.That(scenario.Journal.Prepare(owner, [new(1, owner, false)])).IsTrue();
        var result = RecoveryGuard.Run(Environment.ProcessId, 1, 0x8001, scenario.Token, scenario.Operations);
        await Assert.That(result).IsEqualTo(1);
        await Assert.That(scenario.Platform.Calls).IsEqualTo("R");
        await Assert.That(scenario.Released).IsTrue();
        await Assert.That(scenario.Unregistrations).IsEqualTo(1);
    }

    /// <summary>Checks the journal is replayed even when Windows refuses to start Explorer.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task ExplorerRefusalCannotBlockReplay()
    {
        using var scenario = new GuardScenario();
        var owner = new RecoveryOwner(1, 1, 0);
        await Assert.That(scenario.Journal.Prepare(owner, [new(1, owner, false)])).IsTrue();
        var callsAtLaunch = string.Empty;
        using var platform = new WindowsRecoveryPlatform(scenario.Journal, scenario.Platform, new()
        {
            ShellWindow = static () => 0,
            StartProcess = _ =>
            {
                callsAtLaunch = scenario.Platform.Calls;
                throw new Win32Exception();
            },
        });
        await Assert.That(platform.RestoreExplorer()).IsFalse();
        await Assert.That(callsAtLaunch).IsEqualTo("R");
        await Assert.That(File.Exists(scenario.Path)).IsFalse();
    }

    /// <summary>Checks that a disappearing or inaccessible owner cannot arm the guard.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task OwnerLookupRace()
    {
        foreach (var error in new Exception[] { new Win32Exception(), new InvalidOperationException(), new ArgumentException() })
        {
            await Assert.That(RecoveryGuard.ResolveOwner(1, _ => throw error, static p => p.MainModule)).IsNull();
        }
    }

    /// <summary>Checks the guard stops probing a responsive host when Explorer replaces a secondary bar.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task SecondaryReplacementRevokesResponsiveHost()
    {
        const int ExpectedChecks = 4;
        var platform = new FakeJournalPlatform();
        var explorer = new RecoveryOwner(1, 1, 0);
        long now = 0;
        var probes = 0;
        var posts = 0;
        using var owner = Process.GetCurrentProcess();
        using var release = new ManualResetEvent(false);
        using var request = new ManualResetEvent(false);
        var operations = new GuardOperations
        {
            JournalPlatform = platform,
            ValidateOwner = static (_, _) => true,
            Milliseconds = () => now,
            WaitForSignal = (_, _, _, timeout) =>
            {
                now += timeout;
                return probes > 1 ? 0U : RecoveryConstants.WaitTimeout;
            },
            Responds = _ =>
            {
                platform.ReplacedHandle = Secondary;
                return Interlocked.Increment(ref probes) > 0;
            },
            EmergencyRequested = static () => false,
            PostMessage = (_, _, _, _) => Interlocked.Increment(ref posts) > 0,
        };
        var retry = RecoveryGuard.Observe(owner.SafeHandle, release, (owner.Id, 1, 0x8001), operations, request, [new(1, explorer, false), new(Secondary, explorer, true)]);
        await Assert.That(platform.IdentityChecks).IsEqualTo(ExpectedChecks);
        await Assert.That(probes).IsEqualTo(1);
        await Assert.That(retry).IsTrue();
        await Assert.That(posts).IsEqualTo(1);
        await Assert.That(platform.Calls).IsEmpty();
    }

    /// <summary>Ensures a session query failure or one failed display cannot strand the host.</summary>
    /// <param name="sessionFailure">Whether session identity is unavailable for every display.</param>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task GuardLossRetainsPartialRecovery(bool sessionFailure)
    {
        const int Displays = 2;
        using var scenario = new RecoveryScenario { Count = Displays };
        using var session = new RecoverySession(scenario.Platform);
        await Assert.That(session.Begin(1, 0x8001)).IsTrue();
        scenario.JournalPlatform.SessionFailure = sessionFailure;
        var attempts = 0;
        scenario.JournalPlatform.OnSet = _ =>
        {
            if (Interlocked.Increment(ref attempts) % Displays != 0)
            {
                throw new Win32Exception();
            }
        };
        scenario.Platform.GuardExited(scenario.Guard, EventArgs.Empty);
        await Assert.That(scenario.JournalPlatform.Calls).IsEqualTo(sessionFailure ? "HH" : "HHRRRRRRR");
        await Assert.That(scenario.Withdrawals).IsEqualTo(1);
        await Assert.That(scenario.Fallbacks).IsEqualTo(sessionFailure ? 0 : Displays);
        await Assert.That(File.Exists(scenario.Path)).IsTrue();
        scenario.JournalPlatform.OnSet = null;
        scenario.JournalPlatform.SessionFailure = false;
        await Assert.That(session.CheckHealth()).IsFalse();
        await Assert.That(File.Exists(scenario.Path)).IsFalse();
    }

    /// <summary>Verifies a failed fallback cannot prevent the next monitor from being restored.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task FallbackContinuesAfterNativeFailure()
    {
        var explorer = new RecoveryOwner(1, 1, 0);
        var restored = new List<nint>();
        var native = new RecoveryNativeOperations { RestoreTaskbars = Restore };
        bool Restore(nint[] handles)
        {
            if (handles[0] == 1)
            {
                throw new Win32Exception();
            }

            restored.Add(handles[0]);
            return true;
        }

        native.RestoreSnapshot(new FakeJournalPlatform(), [new(1, explorer, false), new(Secondary, explorer, true)]);
        await Assert.That(restored.SequenceEqual([Secondary])).IsTrue();
    }

    /// <summary>Checks a shell that appears during the last delay is acknowledged.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task ExplorerAppearsAtDeadline()
    {
        var waits = 0;
        var native = new RecoveryNativeOperations { ShellWindow = () => waits == RecoveryConstants.ExplorerPollCount ? 1 : 0, Delay = _ => waits++, StartProcess = static _ => null };
        await Assert.That(WindowsRecoveryPlatform.EnsureExplorerAvailable(native)).IsTrue();
        await Assert.That(waits).IsEqualTo(RecoveryConstants.ExplorerPollCount);
    }
}
