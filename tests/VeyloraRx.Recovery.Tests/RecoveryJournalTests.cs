// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace VeyloraRx.Recovery.Tests;

/// <summary>Exercises durable intent and stale recovery using isolated files and simulated Windows.</summary>
[System.Diagnostics.DebuggerDisplay("RecoveryJournalTests: {_path}")]
public sealed partial class RecoveryJournalTests : IDisposable
{
    /// <summary>Identifies the OwnerCorruption test case.</summary>
    private const int OwnerCorruption = 2;

    /// <summary>Identifies the CountCorruption test case.</summary>
    private const int CountCorruption = 3;

    /// <summary>Identifies the ExcessCountCorruption test case.</summary>
    private const int ExcessCountCorruption = 4;

    /// <summary>Identifies the WindowCorruption test case.</summary>
    private const int WindowCorruption = 5;

    /// <summary>Identifies the SessionCorruption test case.</summary>
    private const int SessionCorruption = 6;

    /// <summary>Identifies the CompletionCorruption test case.</summary>
    private const int CompletionCorruption = 7;

    /// <summary>Identifies the TrailingCorruption test case.</summary>
    private const int TrailingCorruption = 8;

    /// <summary>Identifies an invalid primary or secondary role.</summary>
    private const int RoleCorruption = 9;

    /// <summary>Defines the isolated journal test EntryCountOffset.</summary>
    private const int EntryCountOffset = 20;

    /// <summary>Defines the isolated journal test HeaderBytes.</summary>
    private const int HeaderBytes = 24;

    /// <summary>Defines the isolated journal test ExplorerSessionOffset.</summary>
    private const int ExplorerSessionOffset = 44;

    /// <summary>Defines the isolated journal test OversizedBytes.</summary>
    private const int OversizedBytes = 8_193;

    /// <summary>Defines the isolated journal test ExcessEntries.</summary>
    private const int ExcessEntries = 129;

    /// <summary>Names the second simulated process.</summary>
    private const int ExplorerProcess = 2;

    /// <summary>Stores the exact simulated host lifetime.</summary>
    private static readonly RecoveryOwner Owner = new(1, 1, 0);

    /// <summary>Stores an exact simulated Explorer surface.</summary>
    private static readonly RecoveryWindowIdentity Window = new(1, new(ExplorerProcess, 1, 0), false);

    /// <summary>Owns one test-only journal path.</summary>
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"VeyloraRx.Recovery.Tests.{Guid.NewGuid():N}.journal");

    /// <summary>Checks first use separately from a journal path Windows cannot open as a file.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task OnlyMissingIntentAllowsEmptyRecovery()
    {
        var platform = new FakeJournalPlatform();
        var missing = new RecoveryJournal(Path.Combine(_path, "session.journal"));
        await Assert.That(missing.Recover(platform)).IsTrue();
        var inaccessible = new RecoveryJournal(Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar));
        await Assert.That(() => inaccessible.Recover(platform)).Throws<UnauthorizedAccessException>();
        await Assert.That(platform.Calls).IsEmpty();
    }

    /// <summary>Retries after interrupted staging without overwriting the prior file.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task PriorStagingRemainsInert()
    {
        var prior = $"{_path}.pending";
        await File.WriteAllTextAsync(prior, "interrupted");
        var journal = new RecoveryJournal(_path);
        var platform = new FakeJournalPlatform();
        await Assert.That(journal.Prepare(Owner, [Window])).IsTrue();
        await using (File.Open(_path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            await Assert.That(() => journal.Recover(platform)).Throws<IOException>();
            await Assert.That(platform.Calls).IsEmpty();
        }

        await Assert.That(journal.Recover(platform)).IsTrue();
        await Assert.That(platform.Calls).IsEqualTo("R");
        await Assert.That(await File.ReadAllTextAsync(prior)).IsEqualTo("interrupted");
    }

    /// <summary>Intent is durable before mutation and survives a simulated crash.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task IntentCompletionAndStaleReplay()
    {
        var journal = new RecoveryJournal(_path);
        var platform = new FakeJournalPlatform();
        await Assert.That(journal.Recover(platform)).IsTrue();
        await Assert.That(journal.Hide(Owner, Window, platform)).IsFalse();
        await Assert.That(journal.Prepare(Owner, [Window])).IsTrue();
        await Assert.That(File.Exists(_path)).IsTrue();
        await Assert.That((await File.ReadAllBytesAsync(_path))[^1]).IsEqualTo((byte)0);
        await Assert.That(journal.Prepare(Owner, [Window])).IsFalse();
        await Assert.That(journal.Hide(Owner, Window, platform)).IsTrue();
        await Assert.That((await File.ReadAllBytesAsync(_path))[^1]).IsEqualTo((byte)1);
        await Assert.That(new RecoveryJournal(_path).Recover(platform)).IsTrue();
        await Assert.That(platform.Calls).IsEqualTo("HR");
        await Assert.That(File.Exists(_path)).IsFalse();
        await Assert.That(journal.Hide(Owner, Window, platform)).IsFalse();
    }

    /// <summary>Checks rollback before the caller resumes even if a delayed hide reports failure.</summary>
    /// <param name="reported">Native hide result.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task RevokedHideCompensatesBeforeReturning(bool reported)
    {
        var journal = new RecoveryJournal(_path);
        var lease = true;
        var platform = new FakeJournalPlatform { Success = reported };
        platform.OnSet = visible =>
        {
            lease = false;
            platform.Success = visible || reported;
        };
        await Assert.That(journal.Prepare(Owner, [Window])).IsTrue();
        await Assert.That(journal.Hide(Owner, Window, platform, () => lease)).IsFalse();
        await Assert.That(platform.Calls).IsEqualTo("HR");
        await Assert.That((await File.ReadAllBytesAsync(_path))[^1]).IsEqualTo((byte)0);
        await Assert.That(journal.RestoreOwned(platform, Owner)).IsTrue();
    }

    /// <summary>Only the recorded live owner may authorize immediate guard restoration.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task LiveOwnerAndFailedPostconditionAreRetained()
    {
        var journal = new RecoveryJournal(_path);
        var platform = new FakeJournalPlatform { OwnerAlive = true };
        await Assert.That(journal.Prepare(Owner, [Window])).IsTrue();
        await Assert.That(journal.Recover(platform)).IsFalse();
        await Assert.That(journal.RestoreOwned(platform, Owner with { CreationTicks = ExplorerProcess })).IsFalse();
        await Assert.That(journal.Hide(Owner with { ProcessId = ExplorerProcess }, Window, platform)).IsFalse();
        await Assert.That(journal.Hide(Owner, Window with { Handle = ExplorerProcess }, platform)).IsFalse();
        platform.Match = false;
        await Assert.That(journal.Hide(Owner, Window, platform)).IsFalse();
        platform.Match = true;
        platform.Success = false;
        await Assert.That(journal.Hide(Owner, Window, platform)).IsFalse();
        await Assert.That(journal.RestoreOwned(platform, Owner)).IsFalse();
        await Assert.That(File.Exists(_path)).IsTrue();
        platform.Success = true;
        await Assert.That(journal.RestoreOwned(platform, Owner)).IsTrue();
        await Assert.That(journal.RestoreOwned(platform, Owner)).IsTrue();
    }

    /// <summary>Foreign sessions and uncertain identities remain untouched until verified.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SessionAndExplorerLifetimeIsolation()
    {
        var journal = new RecoveryJournal(_path);
        var platform = new FakeJournalPlatform { SessionId = 1 };
        await Assert.That(journal.Prepare(Owner, [Window])).IsTrue();
        await Assert.That(journal.Recover(platform)).IsFalse();
        platform.SessionId = 0;
        platform.Match = false;
        platform.ExplorerAlive = true;
        await Assert.That(journal.Recover(platform)).IsFalse();
        platform.ExplorerAlive = false;
        await Assert.That(journal.Recover(platform)).IsFalse();
        await Assert.That(journal.RestoreOwned(platform, Owner)).IsFalse();
        await Assert.That(File.Exists(_path)).IsTrue();
        await Assert.That(platform.Calls).IsEqualTo(string.Empty);
    }

    /// <summary>Malformed owners and surface identities cannot create executable recovery state.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RejectsInvalidPreparation()
    {
        var journal = new RecoveryJournal(_path);
        await Assert.That(journal.Prepare(default, [Window])).IsFalse();
        await Assert.That(journal.Prepare(Owner with { CreationTicks = 0 }, [Window])).IsFalse();
        await Assert.That(journal.Prepare(Owner with { SessionId = -1 }, [Window])).IsFalse();
        await Assert.That(journal.Prepare(Owner, [])).IsFalse();
        await Assert.That(journal.Prepare(Owner, new RecoveryWindowIdentity[ExcessEntries])).IsFalse();
        await Assert.That(journal.Prepare(Owner, [Window with { Handle = 0 }])).IsFalse();
        await Assert.That(journal.Prepare(Owner, [Window with { Explorer = default }])).IsFalse();
        await Assert.That(journal.Prepare(Owner, [Window with { Explorer = Window.Explorer with { SessionId = 1 } }])).IsFalse();
        await Assert.That(static () => new RecoveryJournal(string.Empty)).Throws<ArgumentException>();
    }

    /// <summary>Invalid schema and truncated files are retained without desktop mutation.</summary>
    /// <param name="kind">The corruption case.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(4)]
    [Arguments(5)]
    [Arguments(6)]
    [Arguments(7)]
    [Arguments(8)]
    [Arguments(RoleCorruption)]
    public async Task CorruptionFailsClosed(int kind)
    {
        var journal = new RecoveryJournal(_path);
        var platform = new FakeJournalPlatform();
        await Assert.That(journal.Prepare(Owner, [Window])).IsTrue();
        var bytes = await File.ReadAllBytesAsync(_path);
        bytes = Corrupt(bytes, kind);

        await File.WriteAllBytesAsync(_path, bytes);
        await Assert.That(() => journal.Recover(platform)).Throws<InvalidDataException>();
        await Assert.That(File.Exists(_path)).IsTrue();
        await Assert.That(platform.Calls).IsEqualTo(string.Empty);
    }

    /// <summary>Removes only this test's explicitly owned temporary artifacts.</summary>
    public void Dispose()
    {
        File.Delete(_path);
        File.Delete($"{_path}.pending");
    }

    /// <summary>Skips a delayed emergency reveal after retirement or replacement of its transaction.</summary>
    /// <param name="next">Journal state before fallback.</param>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    [Arguments("reused")]
    [Arguments("retired")]
    [Arguments("owner")]
    [Arguments("windows")]
    public async Task DelayedSnapshot(string next)
    {
        using var mapping = System.IO.MemoryMappedFiles.MemoryMappedFile.CreateNew(null, RecoveryConstants.SnapshotBytes);
        using var snapshot = new GuardSnapshot(mapping, Owner);
        var platform = new FakeJournalPlatform();
        var journal = new RecoveryJournal(_path);
        var calls = 0;
        var native = new RecoveryNativeOperations { RestoreTaskbars = _ => Interlocked.Increment(ref calls) > 0 };
        await Assert.That(snapshot.Publish([Window])).IsTrue();
        await Assert.That(journal.Prepare(Owner, [Window], snapshot)).IsTrue();
        await Assert.That(journal.Restore(platform, Owner, snapshot)).IsEqualTo(ReplayResult.Complete);
        if (next == "reused")
        {
            using var replacement = System.IO.MemoryMappedFiles.MemoryMappedFile.CreateNew(null, RecoveryConstants.SnapshotBytes);
            using var peer = new GuardSnapshot(replacement, Owner);
            await Assert.That(peer.Publish([Window])).IsTrue();
            await Assert.That(journal.Prepare(Owner, [Window], peer)).IsTrue();
        }
        else if (next != "retired")
        {
            var owner = next == "owner" ? Owner with { CreationTicks = Owner.CreationTicks + 1 } : Owner;
            var window = next == "windows" ? Window with { Handle = Window.Handle + 1 } : Window;
            await Assert.That(journal.Prepare(owner, [window])).IsTrue();
        }

        journal.RestoreFallback(platform, snapshot, native);
        journal.RestoreFallback(platform, null, native);
        using var idle = System.IO.MemoryMappedFiles.MemoryMappedFile.CreateNew(null, RecoveryConstants.SnapshotBytes);
        using var unarmed = new GuardSnapshot(idle, Owner);
        await Assert.That(unarmed.Publish([Window])).IsTrue();
        journal.RestoreFallback(platform, unarmed, native);
        await Assert.That(calls).IsEqualTo(0);
        await Assert.That(File.Exists(_path)).IsEqualTo(next != "retired");
    }

    /// <summary>Unexpected replay errors propagate without consuming intent or switching to native fallback.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task UnexpectedReplayError()
    {
        using var mapping = System.IO.MemoryMappedFiles.MemoryMappedFile.CreateNew(null, RecoveryConstants.SnapshotBytes);
        using var snapshot = new GuardSnapshot(mapping, Owner);
        var journal = new RecoveryJournal(_path);
        var platform = new FakeJournalPlatform { OnSet = static _ => throw new InvalidOperationException() };
        var calls = 0;
        var native = new RecoveryNativeOperations { RestoreTaskbars = _ => Interlocked.Increment(ref calls) > 0 };
        await Assert.That(snapshot.Publish([Window])).IsTrue();
        await Assert.That(journal.Prepare(Owner, [Window], snapshot)).IsTrue();
        await Assert.That(() => journal.ReplayWithFallback(platform, Owner, snapshot, native)).Throws<InvalidOperationException>();
        await Assert.That(calls).IsEqualTo(0);
        await Assert.That(snapshot.Pending).IsTrue();
        await Assert.That(File.Exists(_path)).IsTrue();
    }

    /// <summary>Retains independent emergency access while the journal file is exclusively open.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task BusyStorageFallback()
    {
        using var mapping = System.IO.MemoryMappedFiles.MemoryMappedFile.CreateNew(null, RecoveryConstants.SnapshotBytes);
        using var snapshot = new GuardSnapshot(mapping, Owner);
        var journal = new RecoveryJournal(_path);
        await Assert.That(snapshot.Publish([Window])).IsTrue();
        await Assert.That(journal.Prepare(Owner, [Window], snapshot)).IsTrue();
        var calls = 0;
        var native = new RecoveryNativeOperations { RestoreTaskbars = _ => Interlocked.Increment(ref calls) > 0 };
        await using var busy = File.Open(_path, FileMode.Open, FileAccess.Read, FileShare.None);
        journal.RestoreFallback(new FakeJournalPlatform(), snapshot, native);
        await Assert.That(calls).IsEqualTo(1);
        await Assert.That(snapshot.Pending).IsTrue();
    }

    /// <summary>A blocked writer cannot strand verified taskbars after a guard emergency.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task FallbackDuringStall()
    {
        using var mapping = System.IO.MemoryMappedFiles.MemoryMappedFile.CreateNew(null, RecoveryConstants.SnapshotBytes);
        using var snapshot = new GuardSnapshot(mapping, Owner);
        var journal = new RecoveryJournal(_path);
        await Assert.That(snapshot.Publish([Window])).IsTrue();
        await Assert.That(journal.Prepare(Owner, [Window], snapshot)).IsTrue();
        using var mutex = new Mutex(false, MutexName(_path));
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var worker = new Thread(() =>
        {
            _ = mutex.WaitOne();
            entered.Set();
            release.Wait();
            mutex.ReleaseMutex();
        });
        var calls = 0;
        var native = new RecoveryNativeOperations { RestoreTaskbars = _ => Interlocked.Increment(ref calls) > 0 };
        worker.Start();
        entered.Wait();
        try
        {
            journal.RestoreFallback(new FakeJournalPlatform(), snapshot, native);
            using var idle = System.IO.MemoryMappedFiles.MemoryMappedFile.CreateNew(null, RecoveryConstants.SnapshotBytes);
            using var retired = new GuardSnapshot(idle, Owner);
            _ = retired.Publish([Window]);
            journal.RestoreFallback(new FakeJournalPlatform(), retired, native);
        }
        finally
        {
            release.Set();
            worker.Join();
        }

        await Assert.That(calls).IsEqualTo(1);
        await Assert.That(File.Exists(_path)).IsTrue();
    }

    /// <summary>Accepts an abandoned writer mutex and recovers the durable transaction.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task AbandonedWriterIsRecovered()
    {
        using var mutex = new Mutex(false, MutexName(_path));
        var worker = new Thread(() => mutex.WaitOne());
        worker.Start();
        worker.Join();
        var journal = new RecoveryJournal(_path);
        await Assert.That(journal.Recover(new FakeJournalPlatform())).IsTrue();
    }

    /// <summary>Refuses a busy transaction within its bounded ownership deadline.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task BusyWriterTimesOutWithoutMutation()
    {
        using var mutex = new Mutex(false, MutexName(_path));
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var worker = new Thread(() =>
        {
            _ = mutex.WaitOne();
            entered.Set();
            release.Wait();
            mutex.ReleaseMutex();
        });
        worker.Start();
        entered.Wait();
        var result = true;
        try
        {
            result = new RecoveryJournal(_path).Recover(new FakeJournalPlatform());
        }
        finally
        {
            release.Set();
            worker.Join();
        }

        await Assert.That(result).IsFalse();
        await Assert.That(File.Exists(_path)).IsFalse();
    }

    /// <summary>Another peer can take ownership during the retry delay without delaying startup again.</summary>
    /// <returns>Journal and lock assertions.</returns>
    [Test]
    public async Task ColdRetryYieldsToWriter()
    {
        var journal = new RecoveryJournal(_path);
        var platform = new FakeJournalPlatform { Success = false };
        await Assert.That(journal.Prepare(Owner, [Window])).IsTrue();
        using var mutex = new Mutex(false, MutexName(_path));
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var worker = new Thread(() =>
        {
            _ = mutex.WaitOne();
            entered.Set();
            const int HoldMilliseconds = 1_000;
            _ = release.Wait(HoldMilliseconds);
            mutex.ReleaseMutex();
        });
        var delay = 0;
        void StartWriter(int milliseconds)
        {
            delay = milliseconds;
            platform.Success = true;
            worker.Start();
            entered.Wait();
        }

        var native = new RecoveryNativeOperations { Delay = StartWriter };
        var result = journal.RecoverShell(platform, native);
        release.Set();
        worker.Join();
        await Assert.That(delay).IsEqualTo(RecoveryConstants.PollMilliseconds);
        await Assert.That(result).IsEqualTo(ReplayResult.Pending);
        await Assert.That(platform.Calls).IsEqualTo("R");
        await Assert.That(File.Exists(_path)).IsTrue();
        await Assert.That(journal.RecoverShell(platform, native)).IsEqualTo(ReplayResult.Complete);
    }

    /// <summary>Computes the isolated test journal's deterministic synchronization name.</summary>
    /// <param name="path">The isolated test journal path.</param>
    /// <returns>The test-only mutex name.</returns>
    private static string MutexName(string path)
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes(Path.GetFullPath(path).ToUpperInvariant());
        return $"Local\\VeyloraRx.Journal.{Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes))}";
    }

    /// <summary>Creates one precise invalid binary-schema condition.</summary>
    /// <param name="bytes">The valid isolated journal bytes.</param>
    /// <param name="kind">The corruption case.</param>
    /// <returns>The corrupted journal bytes.</returns>
    private static byte[] Corrupt(byte[] bytes, int kind)
    {
        switch (kind)
        {
            case 0:
                {
                    bytes = new byte[OversizedBytes];
                    break;
                }

            case 1:
                {
                    bytes[0] = 0;
                    break;
                }

            case OwnerCorruption:
                {
                    Array.Clear(bytes, sizeof(int), sizeof(int));
                    break;
                }

            case CountCorruption:
                {
                    Array.Clear(bytes, EntryCountOffset, sizeof(int));
                    break;
                }

            case ExcessCountCorruption:
                {
                    bytes[EntryCountOffset] = byte.MaxValue;
                    break;
                }

            case WindowCorruption:
                {
                    Array.Clear(bytes, HeaderBytes, sizeof(long));
                    break;
                }

            case SessionCorruption:
                {
                    bytes[ExplorerSessionOffset] = 1;
                    break;
                }

            case RoleCorruption:
                {
                    const int RoleFromEnd = 2;
                    bytes[^RoleFromEnd] = byte.MaxValue;
                    break;
                }

            case CompletionCorruption:
                {
                    bytes[^1] = byte.MaxValue;
                    break;
                }

            case TrailingCorruption:
                {
                    bytes = [.. bytes, 0];
                    break;
                }
        }

        return bytes;
    }
}
