// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.MemoryMappedFiles;

namespace VeyloraRx.Recovery.Tests;

/// <summary>Checks both orderings of a blocked writer and an independent emergency reveal.</summary>
public sealed partial class RecoveryJournalTests
{
    /// <summary>Maximum coordination delay in the isolated worker tests.</summary>
    private const int AdmissionTimeout = 5000;

    /// <summary>A blocked writer cannot hold up a live peer's emergency visibility pass.</summary>
    /// <returns>Time, intent and final replay assertions.</returns>
    [Test]
    public async Task GuardDoesNotWaitBehindJournalWriter()
    {
        using var mapping = MemoryMappedFile.CreateNew(null, RecoveryConstants.SnapshotBytes);
        using var guard = new GuardSnapshot(mapping, Owner);
        var journal = new RecoveryJournal(_path);
        await Assert.That(guard.Publish([Window])).IsTrue();
        await Assert.That(journal.Prepare(Owner, guard.Windows, guard)).IsTrue();
        var platform = new FakeJournalPlatform();
        var calls = 0;
        var native = new RecoveryNativeOperations { RestoreTaskbars = _ => Interlocked.Increment(ref calls) == 1 };
        var complete = true;
        long elapsed = 0;
        WithStalledWriter(() =>
        {
            var start = Environment.TickCount64;
            complete = journal.ReplayWithFallback(platform, Owner, guard, native);
            elapsed = Environment.TickCount64 - start;
        });
        await Assert.That(elapsed).IsLessThan((long)RecoveryConstants.GuardExitMilliseconds);
        await Assert.That(complete).IsFalse();
        await Assert.That(calls).IsEqualTo(1);
        await Assert.That(guard.Pending).IsTrue();
        await Assert.That(File.Exists(_path)).IsTrue();
        await Assert.That(journal.RetryReplay(platform, guard, native)).IsEqualTo(ReplayResult.Complete);
        await Assert.That(guard.Pending).IsFalse();
    }

    /// <summary>A new transaction cannot enter while an emergency call is still changing a surface.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task EmergencyBlocksNewOwner()
    {
        using var mapping = MemoryMappedFile.CreateNew(null, RecoveryConstants.SnapshotBytes);
        using var host = new GuardSnapshot(mapping, Owner);
        using var guard = new GuardSnapshot(mapping, Owner);
        var journal = new RecoveryJournal(_path);
        _ = guard.Counter(journal.CounterName);
        await Assert.That(guard.Publish([Window])).IsTrue();
        await Assert.That(host.Accept(new() { Capture = static _ => Window })).IsTrue();
        await Assert.That(journal.Prepare(Owner, host.Windows, host)).IsTrue();
        var peer = new RecoveryJournal(_path);
        var platform = new FakeJournalPlatform();
        using var start = new ManualResetEventSlim();
        using var complete = new ManualResetEventSlim();
        var retired = false;
        var admitted = true;
        var restored = false;
        var native = new RecoveryNativeOperations { RestoreTaskbars = Reveal };
        WithStalledWriter(
            () => journal.RestoreFallback(platform, guard, native),
            () =>
            {
                if (start.Wait(AdmissionTimeout))
                {
                    retired = peer.Recover(new FakeJournalPlatform());
                    admitted = peer.Prepare(Owner, [Window]);
                    complete.Set();
                }
            });
        await Assert.That(restored).IsTrue();
        await Assert.That(retired).IsTrue();
        await Assert.That(admitted).IsFalse();
        await Assert.That(peer.Prepare(Owner, [Window])).IsTrue();

        bool Reveal(nint[] handles)
        {
            start.Set();
            restored = handles.Length == 1 && complete.Wait(AdmissionTimeout);
            return restored;
        }
    }

    /// <summary>A cold repair can leave the old shared pending bit set. A new owner must still supersede it.</summary>
    /// <param name="guarded">Whether the replacement uses the live protocol.</param>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task SupersededEmergency(bool guarded)
    {
        using var mapping = MemoryMappedFile.CreateNew(null, RecoveryConstants.SnapshotBytes);
        using var guard = new GuardSnapshot(mapping, Owner);
        var old = new RecoveryJournal(_path);
        var peer = new RecoveryJournal(_path);
        _ = guard.Counter(old.CounterName);
        await Assert.That(guard.Publish([Window])).IsTrue();
        using (var host = new GuardSnapshot(mapping, Owner))
        {
            await Assert.That(old.Prepare(Owner, [Window], host)).IsTrue();
        }

        await Assert.That(peer.Recover(new FakeJournalPlatform())).IsTrue();
        await Assert.That(guard.Pending).IsTrue();
        using var replacement = MemoryMappedFile.CreateNew(null, RecoveryConstants.SnapshotBytes);
        using var current = new GuardSnapshot(replacement, Owner);
        await Assert.That(current.Publish([Window])).IsTrue();
        await Assert.That(peer.Prepare(Owner, [Window], guarded ? current : null)).IsTrue();
        var platform = new FakeJournalPlatform();
        var calls = 0;
        var native = new RecoveryNativeOperations { RestoreTaskbars = _ => Interlocked.Increment(ref calls) > 0 };
        WithStalledWriter(() => old.RestoreFallback(platform, guard, native));
        old.RestoreFallback(platform, guard, native);
        await Assert.That(old.Hide(Owner, Window, platform, static () => true, guard)).IsFalse();
        await Assert.That(old.Restore(platform, Owner, guard)).IsEqualTo(ReplayResult.Denied);
        await Assert.That(old.CompleteGuardReplay(platform, native, Owner, [Window], guard)).IsFalse();
        await Assert.That(calls).IsEqualTo(0);
        await Assert.That(platform.Calls).IsEmpty();
        await Assert.That(File.Exists(_path)).IsTrue();
    }

    /// <summary>Invalid or exhausted shared state cannot wrap to an earlier generation.</summary>
    /// <param name="generation">Unusable current value.</param>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    [Arguments(-1L)]
    [Arguments(long.MaxValue)]
    public async Task InvalidGeneration(long generation)
    {
        var journal = new RecoveryJournal(_path);
        using var mapping = MemoryMappedFile.CreateNew(null, RecoveryConstants.SnapshotBytes);
        using var snapshot = new GuardSnapshot(mapping, Owner);
        snapshot.Counter(journal.CounterName).Write(0, generation);
        await Assert.That(journal.Prepare(Owner, [Window], snapshot)).IsFalse();
        await Assert.That(snapshot.Pending).IsFalse();
        await Assert.That(File.Exists(_path)).IsFalse();
    }

    /// <summary>Owns the journal mutex on a dedicated thread during a simulated emergency.</summary>
    /// <param name="emergency">Independent reader action.</param>
    /// <param name="writer">Optional competing transaction.</param>
    /// <exception cref="TimeoutException">The fixture writer failed to acquire its mutex.</exception>
    private void WithStalledWriter(Action emergency, Action? writer = null)
    {
        using var mutex = new Mutex(false, MutexName(_path));
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var worker = new Thread(() =>
        {
            _ = mutex.WaitOne();
            try
            {
                entered.Set();
                writer?.Invoke();
                _ = release.Wait(AdmissionTimeout);
            }
            finally
            {
                mutex.ReleaseMutex();
            }
        });
        worker.Start();
        try
        {
            if (!entered.Wait(AdmissionTimeout))
            {
                throw new TimeoutException("The fixture writer did not acquire its journal mutex.");
            }

            emergency();
        }
        finally
        {
            release.Set();
            worker.Join();
        }
    }
}
