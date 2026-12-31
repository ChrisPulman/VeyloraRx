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
        platform.Reveal(1);
        await Assert.That(scenario.JournalPlatform.Calls).IsEqualTo("HRR");
        await Assert.That(platform.ArmGuard(1, 0x8001)).IsTrue();
    }
}
