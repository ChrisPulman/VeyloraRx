// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.MemoryMappedFiles;
using System.Security.Cryptography;

namespace VeyloraRx.Recovery.Tests;

/// <summary>Replays guarded records after disposing the last in-memory snapshot.</summary>
[System.Diagnostics.DebuggerDisplay("{JournalPath}")]
public sealed class JournalPageTests : IDisposable
{
    /// <summary>Size of an independent intent record.</summary>
    private const int Page = 4096;

    /// <summary>Position of the primary completion marker.</summary>
    private const int Completion = 49;

    /// <summary>Simulated desktop host.</summary>
    private static readonly RecoveryOwner Owner = new(1, 1, 0);

    /// <summary>Simulated Explorer surface.</summary>
    private static readonly RecoveryWindowIdentity Primary = new(1, new(2, 1, 0), false);

    /// <summary>All retained evidence belongs exclusively to this test.</summary>
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory();

    /// <summary>Gets the private journal path.</summary>
    private string JournalPath => Path.Join(_folder.FullName, "intent");

    /// <summary>Compares published bytes to the original BinaryWriter format including padding.</summary>
    /// <param name="guarded">Whether to write both protected copies.</param>
    /// <returns>Assertions against the independently serialized record.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Prepare_OriginalFormat_IdenticalBytes(bool guarded)
    {
        const long Lifetime = 0x102030405060708;
        const int Session = 33;
        var owner = Owner with { CreationTicks = Lifetime, SessionId = Session };
        var explorer = Primary.Explorer with { SessionId = Session, CreationTicks = Lifetime + 1 };
        RecoveryWindowIdentity[] windows = [new(Lifetime, explorer, false), new(Lifetime + 1, explorer, true)];
        using var mapping = MemoryMappedFile.CreateNew(null, RecoveryConstants.SnapshotBytes);
        using var snapshot = new GuardSnapshot(mapping, owner);
        var journal = new RecoveryJournal(JournalPath);
        await Assert.That(snapshot.Publish(windows)).IsTrue();
        await Assert.That(journal.Prepare(owner, windows, guarded ? snapshot : null)).IsTrue();
        var actual = await File.ReadAllBytesAsync(JournalPath);
        var expected = OriginalFormat(guarded, owner, windows);
        await Assert.That(actual.AsSpan().SequenceEqual(expected)).IsTrue();
        var platform = new FakeJournalPlatform { SessionId = Session };
        await Assert.That(journal.RestoreOwned(platform, owner)).IsTrue();
        await Assert.That(platform.Calls).IsEqualTo("RR");
    }

    /// <summary>Every truncated legacy header and entry must fail before any visibility operation.</summary>
    /// <returns>Assertions on each byte boundary.</returns>
    [Test]
    public async Task Legacy_TruncatedAtEachByte_NoMutation()
    {
        var bytes = OriginalFormat(false, Owner, [Primary]);
        var platform = new FakeJournalPlatform();
        var journal = new RecoveryJournal(JournalPath);
        for (var length = 0; length < bytes.Length; length++)
        {
            await File.WriteAllBytesAsync(JournalPath, bytes.AsMemory(0, length));
            await Assert.That(() => journal.Recover(platform)).Throws<InvalidDataException>();
        }

        await Assert.That(platform.Calls).IsEmpty();
    }

    /// <summary>Checks either record can independently restore the taskbar and preserve evidence.</summary>
    /// <param name="damage">Fault location.</param>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    [Arguments("first")]
    [Arguments("second")]
    [Arguments("truncated")]
    [Arguments("marker")]
    public async Task OneSurvivor(string damage)
    {
        var bytes = await Capture(JournalPath, Owner);
        if (damage == "truncated")
        {
            bytes = bytes[..Page];
        }
        else
        {
            var offset = damage switch
            {
                "second" => Page,
                "marker" => Completion,
                _ => 0,
            };
            bytes[offset] ^= byte.MaxValue;
        }

        await File.WriteAllBytesAsync(JournalPath, bytes);
        var journal = new RecoveryJournal(JournalPath);
        var platform = new FakeJournalPlatform { OwnerAlive = true };
        await Assert.That(journal.Hide(Owner, Primary, platform)).IsFalse();
        await Assert.That(journal.Recover(platform)).IsFalse();
        await Assert.That(platform.Calls).IsEmpty();
        platform.OwnerAlive = false;
        platform.SessionId = 1;
        await Assert.That(journal.Recover(platform)).IsFalse();
        platform.SessionId = 0;
        await Assert.That(journal.Recover(platform)).IsTrue();
        await Assert.That(journal.Recover(platform)).IsTrue();
        await Assert.That(platform.Calls).IsEqualTo("R");
        await Assert.That(File.Exists(JournalPath)).IsFalse();
        var saved = Directory.GetFiles(_folder.FullName, "intent.damaged.*");
        await Assert.That(saved.Length).IsEqualTo(1);
        var evidence = await File.ReadAllBytesAsync(saved[0]);
        await Assert.That(evidence.AsSpan().SequenceEqual(bytes)).IsTrue();
    }

    /// <summary>Rejects conflicting valid identities and the loss of both records.</summary>
    /// <param name="conflict">Whether a second transaction supplies a valid but different record.</param>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task NoConsensus(bool conflict)
    {
        var bytes = await Capture(JournalPath, Owner);
        if (conflict)
        {
            var other = await Capture(Path.Join(_folder.FullName, "other"), Owner with { CreationTicks = Owner.CreationTicks + 1 });
            other.AsSpan(Page).CopyTo(bytes.AsSpan(Page));
        }
        else
        {
            bytes[0] ^= byte.MaxValue;
            bytes[Page] ^= byte.MaxValue;
        }

        await File.WriteAllBytesAsync(JournalPath, bytes);
        var platform = new FakeJournalPlatform();
        var journal = new RecoveryJournal(JournalPath);
        await Assert.That(() => journal.Recover(platform)).Throws<InvalidDataException>();
        await Assert.That(platform.Calls).IsEmpty();
        var retained = await File.ReadAllBytesAsync(JournalPath);
        await Assert.That(retained.AsSpan().SequenceEqual(bytes)).IsTrue();
    }

    /// <summary>Checks damage during replacement discovery is re-evaluated under the lock.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task ReplacementRechecksEvidence()
    {
        var bytes = await Capture(JournalPath, Owner);
        var journal = new RecoveryJournal(JournalPath);
        var platform = new FakeJournalPlatform { ReplacedHandle = Primary.Handle };
        bool Replace()
        {
            bytes[0] = 0;
            File.WriteAllBytes(JournalPath, bytes);
            return true;
        }

        var native = new RecoveryNativeOperations { ShellWindow = static () => 1, PrimaryVisible = Replace };
        await Assert.That(journal.RecoverShell(platform, native)).IsEqualTo(ReplayResult.Complete);
        await Assert.That(platform.Calls).IsEmpty();
        await Assert.That(Directory.GetFiles(_folder.FullName, "intent.damaged.*").Length).IsEqualTo(1);
    }

    /// <summary>Two intact pages cannot override a live guard's independently captured identity.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task LiveSnapshotDisagrees()
    {
        var bytes = await Capture(JournalPath, Owner);
        using var mapping = MemoryMappedFile.CreateNew(null, RecoveryConstants.SnapshotBytes);
        using var snapshot = new GuardSnapshot(mapping, Owner);
        await Assert.That(snapshot.Publish([Primary with { Secondary = true }])).IsTrue();
        snapshot.Pending = true;
        var journal = new RecoveryJournal(JournalPath);
        var platform = new FakeJournalPlatform();
        await Assert.That(journal.Hide(Owner, Primary, platform, static () => true, snapshot)).IsFalse();
        await Assert.That(() => journal.Restore(platform, Owner, snapshot)).Throws<InvalidDataException>();
        await Assert.That(snapshot.Pending).IsTrue();
        await Assert.That(platform.Calls).IsEmpty();
        var retained = await File.ReadAllBytesAsync(JournalPath);
        await Assert.That(retained.AsSpan().SequenceEqual(bytes)).IsTrue();
    }

    /// <summary>Exercises the final mutable marker and every identity in the largest transaction.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task MaximumTaskbarBatch()
    {
        var windows = new RecoveryWindowIdentity[RecoveryConstants.MaximumTaskbars];
        for (var index = 0; index < windows.Length; index++)
        {
            windows[index] = Primary with { Handle = index + 1, Secondary = index != 0 };
        }

        using var mapping = MemoryMappedFile.CreateNew(null, RecoveryConstants.SnapshotBytes);
        using var snapshot = new GuardSnapshot(mapping, Owner);
        var journal = new RecoveryJournal(JournalPath);
        var platform = new FakeJournalPlatform();
        await Assert.That(snapshot.Publish(windows)).IsTrue();
        await Assert.That(journal.Prepare(Owner, windows, snapshot)).IsTrue();
        await Assert.That(journal.Hide(Owner, windows[^1], platform)).IsTrue();
        await Assert.That(journal.Restore(platform, Owner, snapshot)).IsEqualTo(ReplayResult.Complete);
        await Assert.That(platform.Calls).IsEqualTo($"H{new string('R', windows.Length)}");
        await Assert.That(snapshot.Pending).IsFalse();
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _folder.Delete(true);

    /// <summary>Builds the previous writer's exact binary layout.</summary>
    /// <param name="guarded">Whether to duplicate the page.</param>
    /// <param name="owner">Host identity.</param>
    /// <param name="windows">Taskbar identities.</param>
    /// <returns>Original on-disk bytes.</returns>
    private static byte[] OriginalFormat(bool guarded, RecoveryOwner owner, RecoveryWindowIdentity[] windows)
    {
        const int Legacy = 0x46525831;
        const int Guarded = 0x46525832;
        using var stream = new MemoryStream(Page);
        using var writer = new BinaryWriter(stream);
        writer.Write(guarded ? Guarded : Legacy);
        writer.Write(owner.ProcessId);
        writer.Write(owner.CreationTicks);
        writer.Write(owner.SessionId);
        writer.Write(windows.Length);
        foreach (var window in windows)
        {
            writer.Write(window.Handle);
            writer.Write(window.Explorer.ProcessId);
            writer.Write(window.Explorer.CreationTicks);
            writer.Write(window.Explorer.SessionId);
            writer.Write(window.Secondary);
            writer.Write(false);
        }

        if (!guarded)
        {
            return stream.ToArray();
        }

        var bytes = stream.GetBuffer();
        _ = SHA256.HashData(bytes.AsSpan(..^SHA256.HashSizeInBytes), bytes.AsSpan(^SHA256.HashSizeInBytes..));
        return [.. bytes, .. bytes];
    }

    /// <summary>Publishes and mutates an isolated guarded journal.</summary>
    /// <param name="path">Fixture path.</param>
    /// <param name="owner">Exact process identity.</param>
    /// <returns>Journal bytes after one completed hide.</returns>
    private static async Task<byte[]> Capture(string path, RecoveryOwner owner)
    {
        using var mapping = MemoryMappedFile.CreateNew(null, RecoveryConstants.SnapshotBytes);
        using var snapshot = new GuardSnapshot(mapping, owner);
        var journal = new RecoveryJournal(path);
        await Assert.That(snapshot.Publish([Primary])).IsTrue();
        await Assert.That(journal.Prepare(owner, snapshot.Windows, snapshot)).IsTrue();
        await Assert.That(journal.Hide(owner, Primary, new FakeJournalPlatform())).IsTrue();
        var data = await File.ReadAllBytesAsync(path);
        await Assert.That(data.Length).IsEqualTo(Page + Page);
        await Assert.That(data[Completion]).IsEqualTo((byte)1);
        await Assert.That(data[Page + Completion]).IsEqualTo((byte)0);
        return data;
    }
}
