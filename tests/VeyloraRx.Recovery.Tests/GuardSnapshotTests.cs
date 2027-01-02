// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.MemoryMappedFiles;

namespace VeyloraRx.Recovery.Tests;

/// <summary>Exercises the live recovery handshake without touching Explorer.</summary>
public sealed class GuardSnapshotTests
{
    /// <summary>Process created after the original owner exited.</summary>
    private const long Restarted = 2;

    /// <summary>Owner of this test handshake.</summary>
    private static readonly RecoveryOwner Owner = new(1, 1, 0);

    /// <summary>First originally visible taskbar.</summary>
    private static readonly RecoveryWindowIdentity Primary = new(1, Owner, false);

    /// <summary>Second originally visible taskbar.</summary>
    private static readonly RecoveryWindowIdentity Secondary = new(2, Owner, true);

    /// <summary>Restored taskbars can be raised without acknowledging a frozen host.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task StalledHostYieldsToRestoredTaskbars()
    {
        using var scenario = new GuardScenario { VisiblePolls = RecoveryConstants.VisibilityAttempts + 1 };
        using var guard = scenario.OpenSnapshot(Owner);
        RecoveryGuard.PrioritizeTaskbars(null, scenario.Operations);
        await Assert.That(guard.Publish([Primary, Secondary])).IsTrue();
        RecoveryGuard.PrioritizeTaskbars(guard, scenario.Operations);
        await Assert.That(scenario.Journal.Prepare(Owner, guard.Windows, guard)).IsTrue();
        RecoveryGuard.PrioritizeTaskbars(guard, scenario.Operations);
        await Assert.That(scenario.Raised).IsEmpty();
        await Assert.That(RecoveryGuard.RestoreGuardTransaction(Owner, guard, 1, scenario.Operations)).IsFalse();
        await Assert.That(scenario.Raised.Count).IsEqualTo(guard.Windows.Length);
        await Assert.That(scenario.Raised[0]).IsEqualTo((nint)Primary.Handle);
        await Assert.That(scenario.Raised[1]).IsEqualTo((nint)Secondary.Handle);
        scenario.Raised.Clear();
        scenario.Platform.ReplacedHandle = Secondary.Handle;
        guard.Windows[0] = Primary with { Explorer = Owner with { SessionId = 1 } };
        RecoveryGuard.PrioritizeTaskbars(guard, scenario.Operations);
        await Assert.That(scenario.Raised).IsEmpty();
    }

    /// <summary>Checks reservation cleanup independently of window visibility and normal host release.</summary>
    /// <param name="emergency">Whether the desktop may be stalled.</param>
    /// <param name="hidden">Whether the original surfaces have withdrawn.</param>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    [Arguments(true, true)]
    [Arguments(false, true)]
    [Arguments(false, false)]
    public async Task ReservationCleanupAfterReplay(bool emergency, bool hidden)
    {
        using var scenario = new GuardScenario { VisiblePolls = hidden ? 0 : RecoveryConstants.VisibilityAttempts + 1 };
        using var guard = scenario.OpenSnapshot(Owner);
        await Assert.That(guard.Publish([Primary])).IsTrue();
        await Assert.That(scenario.Journal.Prepare(Owner, guard.Windows, guard)).IsTrue();
        var result = RecoveryGuard.RestoreGuardTransaction(Owner, guard, 1, scenario.Operations, emergency);
        await Assert.That(result).IsEqualTo(hidden);
        await Assert.That(scenario.Raised.Count).IsEqualTo(hidden ? 0 : 1);
        await Assert.That(scenario.ReleasedBars.Count).IsEqualTo(emergency || !hidden ? 1 : 0);
    }

    /// <summary>Appbar removal requires the current retired generation and original primary window.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task OnlyRetiredOwnedBarsAreReleased()
    {
        using var scenario = new GuardScenario();
        using var guard = scenario.OpenSnapshot(Owner);
        RecoveryGuard.ReleaseReservations(null, scenario.Operations, 1);
        await Assert.That(guard.Publish([Primary])).IsTrue();
        RecoveryGuard.ReleaseReservations(guard, scenario.Operations, 1);
        await Assert.That(scenario.Journal.Prepare(Owner, guard.Windows, guard)).IsTrue();
        RecoveryGuard.ReleaseReservations(guard, scenario.Operations, 1);
        await Assert.That(scenario.Journal.Restore(scenario.Platform, Owner, guard)).IsEqualTo(ReplayResult.Complete);
        scenario.ValidOwner = false;
        RecoveryGuard.ReleaseReservations(guard, scenario.Operations, 1);
        await Assert.That(scenario.ReleasedBars).IsEmpty();
        scenario.ValidOwner = true;
        RecoveryGuard.ReleaseReservations(guard, scenario.Operations, 1);
        await Assert.That(scenario.ReleasedBars.Count).IsEqualTo(1);
        await Assert.That(scenario.ReleasedBars[0]).IsEqualTo(((nint)1, Owner.ProcessId));
    }

    /// <summary>Checks that a mismatched peer never obtains mutation authority.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RefusesChangedLifetimesAndRoles()
    {
        using var mapping = MemoryMappedFile.CreateNew(null, RecoveryConstants.SnapshotBytes);
        using var guard = new GuardSnapshot(mapping, Owner);
        using var host = new GuardSnapshot(mapping, Owner);
        using var other = new GuardSnapshot(mapping, Owner with { CreationTicks = Restarted });
        var native = new RecoveryNativeOperations { Capture = static id => id == 1 ? Primary : Secondary };
        await Assert.That(host.Accept(native)).IsFalse();
        await Assert.That(guard.Publish([Primary, Secondary])).IsTrue();
        await Assert.That(other.Accept(native)).IsFalse();
        guard.Pending = true;
        await Assert.That(host.Accept(native)).IsFalse();
        guard.Pending = false;
        await Assert.That(host.Accept(new() { Capture = static _ => throw new ArgumentException() })).IsFalse();
        await Assert.That(host.Accept(new() { Capture = static _ => Primary with { Explorer = Owner with { CreationTicks = Restarted } } })).IsFalse();
        await Assert.That(host.Accept(new() { Capture = static _ => Primary })).IsFalse();
        await Assert.That(host.Windows).IsEmpty();
        await Assert.That(host.Accept(native)).IsTrue();
        await Assert.That(host.Windows[0]).IsEqualTo(Primary);
        await Assert.That(host.Windows[1]).IsEqualTo(Secondary);
    }

    /// <summary>Proves invalid shared counts are rejected before allocation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CorruptSnapshotCount()
    {
        using var mapping = MemoryMappedFile.CreateNew(null, RecoveryConstants.SnapshotBytes);
        using var guard = new GuardSnapshot(mapping, Owner);
        using var host = new GuardSnapshot(mapping, Owner);
        using var view = mapping.CreateViewAccessor();
        await Assert.That(guard.Publish([Primary])).IsTrue();
        view.Write(sizeof(int), 0);
        await Assert.That(host.Accept(new())).IsFalse();
        view.Write(sizeof(int), int.MaxValue);
        await Assert.That(host.Accept(new())).IsFalse();
    }

    /// <summary>Checks that a lost file is replayed exactly once across independent views.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PeerRestoresMissingFileOnce()
    {
        using var scenario = new GuardScenario();
        using var mapping = MemoryMappedFile.CreateNew(null, RecoveryConstants.SnapshotBytes);
        using var guard = new GuardSnapshot(mapping, Owner);
        using var host = new GuardSnapshot(mapping, Owner);
        var journal = scenario.Journal;
        await Assert.That(guard.Publish([Primary])).IsTrue();
        await Assert.That(host.Accept(scenario.Operations.Native)).IsTrue();
        await Assert.That(journal.Restore(scenario.Platform, Owner, guard)).IsEqualTo(ReplayResult.Complete);
        await Assert.That(scenario.Platform.Calls).IsEmpty();
        await Assert.That(journal.Prepare(Owner, host.Windows, host)).IsTrue();
        await Assert.That(guard.Pending).IsTrue();
        await Assert.That(journal.Hide(Owner, Primary, scenario.Platform)).IsTrue();
        File.Delete(scenario.Path);
        await Assert.That(journal.Restore(scenario.Platform, Owner with { CreationTicks = Restarted }, guard)).IsEqualTo(ReplayResult.Denied);
        scenario.Platform.Success = false;
        await Assert.That(journal.Restore(scenario.Platform, Owner, guard)).IsEqualTo(ReplayResult.Pending);
        await Assert.That(host.Pending).IsTrue();
        scenario.Platform.Success = true;
        await Assert.That(journal.Restore(scenario.Platform, Owner, guard)).IsEqualTo(ReplayResult.Complete);
        await Assert.That(host.Pending).IsFalse();
        await Assert.That(journal.Restore(scenario.Platform, Owner, host)).IsEqualTo(ReplayResult.Complete);
        await Assert.That(scenario.Platform.Calls).IsEqualTo("HRR");
    }

    /// <summary>Retains both intent records through a guard timeout and clears them only on a verified retry.</summary>
    /// <param name="lostJournal">Whether the shared copy is the only surviving record.</param>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task GuardRetainsRetiredPrimary(bool lostJournal)
    {
        using var scenario = new GuardScenario();
        using var mapping = MemoryMappedFile.CreateNew(null, RecoveryConstants.SnapshotBytes);
        using var guard = new GuardSnapshot(mapping, Owner);
        var original = Primary with { Explorer = Owner with { ProcessId = (int)Restarted } };
        await Assert.That(guard.Publish([original, Secondary])).IsTrue();
        await Assert.That(scenario.Journal.Prepare(Owner, guard.Windows, guard)).IsTrue();
        if (lostJournal)
        {
            File.Delete(scenario.Path);
        }

        scenario.Platform.OwnerAlive = true;
        scenario.Platform.ReplacedHandle = original.Handle;
        scenario.PrimaryVisible = static () => false;
        await Assert.That(RecoveryGuard.RestoreGuardTransaction(Owner, guard, 1, scenario.Operations)).IsFalse();
        await Assert.That(scenario.Withdrawals).IsEqualTo(1);
        await Assert.That(scenario.Unregistrations).IsEqualTo(1);
        await Assert.That(scenario.Platform.Calls).IsEqualTo("RRRRRR");
        await Assert.That(guard.Pending).IsTrue();
        await Assert.That(File.Exists(scenario.Path)).IsEqualTo(!lostJournal);
        scenario.PrimaryVisible = static () => true;
        await Assert.That(RecoveryGuard.RestoreGuardTransaction(Owner, guard, 1, scenario.Operations)).IsTrue();
        await Assert.That(scenario.Platform.Calls).IsEqualTo("RRRRRRR");
        await Assert.That(guard.Pending).IsFalse();
        await Assert.That(File.Exists(scenario.Path)).IsFalse();
    }

    /// <summary>Only acknowledge a concurrent host restore when the original lease is still current.</summary>
    /// <param name="replace">Whether a new takeover reserves the generation before acknowledgement.</param>
    /// <returns>Assertions after host replay during the guard's shell check.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task HostFinishesDuringGuardVerification(bool replace)
    {
        using var scenario = new GuardScenario();
        using var mapping = MemoryMappedFile.CreateNew(null, RecoveryConstants.SnapshotBytes);
        using var guard = new GuardSnapshot(mapping, Owner);
        using var host = new GuardSnapshot(mapping, Owner);
        await Assert.That(guard.Publish([Primary])).IsTrue();
        await Assert.That(host.Accept(scenario.Operations.Native)).IsTrue();
        await Assert.That(scenario.Journal.Prepare(Owner, host.Windows, host)).IsTrue();
        await Assert.That(scenario.Journal.PeerRetired(guard)).IsFalse();
        scenario.Platform.Success = false;
        var result = ReplayResult.Pending;
        scenario.PrimaryVisible = () =>
        {
            scenario.Platform.Success = true;
            result = scenario.Journal.Restore(scenario.Platform, Owner, host);
            if (replace)
            {
                _ = scenario.Journal.Prepare(Owner, [Primary]);
            }

            return true;
        };

        var completed = RecoveryGuard.RestoreGuardTransaction(Owner, guard, 1, scenario.Operations);
        await Assert.That(result).IsEqualTo(ReplayResult.Complete);
        await Assert.That(guard.Pending).IsFalse();
        await Assert.That(completed).IsEqualTo(!replace);
        await Assert.That(scenario.Platform.Calls).IsEqualTo("RRR");
        await Assert.That(File.Exists(scenario.Path)).IsEqualTo(replace);
    }

    /// <summary>Release without a completed host replay leaves the guard responsible for the taskbar.</summary>
    /// <returns>Assertions after a simulated owner stalls immediately after release.</returns>
    [Test]
    public async Task ReleaseBeforeOwnerRestore()
    {
        const int FirstRetry = 2;
        using var scenario = new GuardScenario { ExitSignal = 1 };
        using var host = scenario.OpenSnapshot(Owner);
        var prepared = false;
        scenario.OnWait = () =>
        {
            prepared = host.Accept(scenario.Operations.Native) && scenario.Journal.Prepare(Owner, host.Windows, host);
        };
        scenario.Platform.OnSet = _ => scenario.Platform.Success = scenario.Delays >= FirstRetry;
        var status = RecoveryGuard.Run(Environment.ProcessId, 1, 0x8001, scenario.Token, scenario.Operations);
        await Assert.That(prepared).IsTrue();
        await Assert.That(status).IsEqualTo(0);
        await Assert.That(scenario.Platform.Calls).IsEqualTo("RRR");
        await Assert.That(scenario.Fallbacks).IsEqualTo(1);
        await Assert.That(scenario.Delays).IsEqualTo(FirstRetry);
        await Assert.That(host.Pending).IsFalse();
        await Assert.That(File.Exists(scenario.Path)).IsFalse();
    }

    /// <summary>Retries after the parent and immediate fallback have both failed, without repeating withdrawal.</summary>
    /// <param name="recover">Whether Explorer starts accepting visibility updates.</param>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task ParentExitWaitsForSlowTaskbar(bool recover)
    {
        const int Exhausted = 6;
        const int Restored = 3;
        using var scenario = new GuardScenario();
        using var mapping = MemoryMappedFile.CreateNew(null, RecoveryConstants.SnapshotBytes);
        using var guard = new GuardSnapshot(mapping, Owner);
        await Assert.That(guard.Publish([Primary])).IsTrue();
        await Assert.That(scenario.Journal.Prepare(Owner, guard.Windows, guard)).IsTrue();
        scenario.Platform.OnSet = _ => scenario.Platform.Success = recover && scenario.Delays >= Restored;
        var result = RecoveryGuard.RestoreGuardTransaction(Owner, guard, 1, scenario.Operations);
        await Assert.That(result).IsEqualTo(recover);
        await Assert.That(guard.Pending).IsEqualTo(!recover);
        await Assert.That(File.Exists(scenario.Path)).IsEqualTo(!recover);
        await Assert.That(scenario.Delays).IsEqualTo(recover ? Restored : Exhausted);
        await Assert.That(scenario.Fallbacks).IsEqualTo(1);
        await Assert.That(scenario.Unregistrations).IsEqualTo(1);
        await Assert.That(scenario.Withdrawals).IsEqualTo(1);
    }

    /// <summary>Skips a delayed show across sessions and preserves intent through a temporary lookup failure.</summary>
    /// <param name="denied">Whether a different session has taken over.</param>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task ParentExitRevalidatesEachAttempt(bool denied)
    {
        using var scenario = new GuardScenario();
        using var mapping = MemoryMappedFile.CreateNew(null, RecoveryConstants.SnapshotBytes);
        using var guard = new GuardSnapshot(mapping, Owner);
        await Assert.That(guard.Publish([Secondary])).IsTrue();
        await Assert.That(scenario.Journal.Prepare(Owner, guard.Windows, guard)).IsTrue();
        var delays = new List<int>();
        var native = new RecoveryNativeOperations
        {
            ShellWindow = static () => 1,
            PrimaryVisible = static () => false,
            Delay = milliseconds =>
            {
                delays.Add(milliseconds);
                scenario.Platform.SessionId = denied ? 1 : Owner.SessionId;
                scenario.Platform.SessionFailure = !denied && delays.Count == 1;
            },
        };
        await Assert.That(scenario.Journal.RetryWithoutHost(scenario.Platform, guard, native)).IsEqualTo(!denied);
        await Assert.That(guard.Pending).IsEqualTo(denied);
        await Assert.That(scenario.Platform.Calls).IsEqualTo(denied ? string.Empty : "R");
        await Assert.That(string.Join(',', delays)).IsEqualTo(denied ? "250" : "250,500");
    }

    /// <summary>Abandons further waits when a replacement reserves the next generation.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task ParentExitYieldsImmediatelyToReplacement()
    {
        using var scenario = new GuardScenario();
        using var mapping = MemoryMappedFile.CreateNew(null, RecoveryConstants.SnapshotBytes);
        using var guard = new GuardSnapshot(mapping, Owner);
        await Assert.That(guard.Publish([Primary])).IsTrue();
        await Assert.That(scenario.Journal.Prepare(Owner, guard.Windows, guard)).IsTrue();
        guard.Counter(scenario.Journal.CounterName).Write(0, guard.Generation + 1);
        await Assert.That(scenario.Journal.RetryWithoutHost(scenario.Platform, guard, scenario.Operations.Native)).IsFalse();
        await Assert.That(scenario.Delays).IsEqualTo(0);
        await Assert.That(scenario.Platform.Calls).IsEmpty();
        await Assert.That(guard.Pending).IsTrue();
    }

    /// <summary>Confirms that a failed commit keeps the transaction and never acknowledges success.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task GuardRechecksBeforeRetirement()
    {
        using var scenario = new GuardScenario();
        scenario.Platform.Match = false;
        await Assert.That(scenario.Journal.Prepare(Owner, [Primary])).IsTrue();
        scenario.PrimaryVisible = () =>
        {
            scenario.Platform.SessionFailure = true;
            return true;
        };
        await Assert.That(RecoveryGuard.RestoreGuardTransaction(Owner, null, 1, scenario.Operations)).IsFalse();
        await Assert.That(File.Exists(scenario.Path)).IsTrue();
        scenario.Platform.SessionFailure = false;
        scenario.PrimaryVisible = () =>
        {
            scenario.PrimaryVisible = static () => false;
            return true;
        };
        await Assert.That(RecoveryGuard.RestoreGuardTransaction(Owner, null, 1, scenario.Operations)).IsFalse();
        await Assert.That(File.Exists(scenario.Path)).IsTrue();
        await Assert.That(scenario.Platform.Calls).IsEmpty();
    }

    /// <summary>Checks direct Reveal and unexpected guard loss without a real shell or guard.</summary>
    /// <param name="exit">Whether a guard process exit initiates repair.</param>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task HostKeepsMissingPrimary(bool exit)
    {
        using var scenario = new RecoveryScenario { PrimaryVisible = false };
        using var session = new RecoverySession(scenario.Platform);
        await Assert.That(session.Begin(1, 0x8001)).IsTrue();
        scenario.JournalPlatform.ReplacedHandle = 1;
        if (exit)
        {
            scenario.Platform.GuardExited(scenario.Guard, EventArgs.Empty);
        }
        else
        {
            session.Reveal();
        }

        await Assert.That(scenario.Withdrawals).IsEqualTo(1);
        await Assert.That(File.Exists(scenario.Path)).IsTrue();
        await Assert.That(scenario.Platform.ArmGuard(1, 0x8001)).IsFalse();
        scenario.PrimaryVisible = true;
        session.Reveal();
        await Assert.That(File.Exists(scenario.Path)).IsFalse();
        await Assert.That(scenario.JournalPlatform.Calls).IsEqualTo("H");
    }

    /// <summary>Verifies a timed-out handshake cannot reuse an earlier accepted snapshot.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RearmRequiresFreshReadiness()
    {
        using var scenario = new RecoveryScenario();
        var platform = scenario.Platform;
        await Assert.That(platform.ArmGuard(1, 0x8001)).IsTrue();
        platform.Reveal(1);
        scenario.Ready = false;
        await Assert.That(platform.ArmGuard(1, 0x8001)).IsFalse();
        await Assert.That(platform.ArmGuard(1, 0x8001)).IsFalse();
        await Assert.That(platform.TakeOver()).IsFalse();
        await Assert.That(scenario.JournalPlatform.Calls).IsEmpty();
    }

    /// <summary>Checks that outstanding recovery prevents another guard from taking over.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RetryBeforeNewGuard()
    {
        using var scenario = new RecoveryScenario();
        var platform = scenario.Platform;
        await Assert.That(platform.ArmGuard(1, 0x8001)).IsTrue();
        await Assert.That(platform.TakeOver()).IsTrue();
        File.Delete(scenario.Path);
        scenario.JournalPlatform.Success = false;
        platform.Reveal(1);
        await Assert.That(platform.ArmGuard(1, 0x8001)).IsFalse();
        scenario.JournalPlatform.Success = true;
        await Assert.That(platform.ArmGuard(1, 0x8001)).IsTrue();
        await Assert.That(scenario.JournalPlatform.Calls).IsEqualTo("HRRRR");
        await Assert.That(platform.IsGuardAlive).IsTrue();
    }
}
