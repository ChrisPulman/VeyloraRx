// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;

namespace VeyloraRx.Recovery;

/// <summary>Durable bounded intent log for reversible taskbar visibility, serialized across host and guard.</summary>
[System.Diagnostics.DebuggerDisplay("{_path}")]
public sealed class RecoveryJournal
{
    /// <summary>Identifies the allowlisted binary schema.</summary>
    private const int Magic = 0x46525831;

    /// <summary>Defines the fixed schema header length.</summary>
    private const int JournalHeaderBytes = 24;

    /// <summary>Defines the fixed schema surface entry length.</summary>
    private const int JournalEntryBytes = 26;

    /// <summary>Limits a journal to a small fixed bound before reading it.</summary>
    private const int MaximumBytes = 8192;

    /// <summary>Stores the canonical user-controlled journal location.</summary>
    private readonly string _path;

    /// <summary>Serializes host and guard journal operations in this session.</summary>
    private readonly string _mutexName;

    /// <summary>Initializes a new instance of the <see cref="RecoveryJournal"/> class.</summary>
    /// <param name="path">The journal path, supplied by the trusted host rather than journal contents.</param>
    public RecoveryJournal(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _path = Path.GetFullPath(path);
        _mutexName = $"Local\\VeyloraRx.Journal.{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(_path.ToUpperInvariant())))}";
    }

    /// <summary>Gets the session-local request name specific to this journal.</summary>
    internal string RequestName => $"{_mutexName}.Reveal";

    /// <summary>Gets the session-local completion name specific to this journal.</summary>
    internal string CompletionName => $"{_mutexName}.Restored";

    /// <summary>Flushes all original visibility intents before the first desktop mutation.</summary>
    /// <param name="owner">The exact host lifetime.</param>
    /// <param name="windows">The originally visible, verified taskbars.</param>
    /// <returns>Whether a new transaction was durably prepared without overwriting an existing owner.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Prepare(RecoveryOwner owner, IReadOnlyList<RecoveryWindowIdentity> windows) =>
        Prepare(owner, windows, null);

    /// <summary>Hides one surface only while its matching durable transaction is still owned.</summary>
    /// <param name="owner">The exact transaction owner.</param>
    /// <param name="window">The recorded surface identity.</param>
    /// <param name="platform">The visibility and identity adapter.</param>
    /// <returns>Whether the surface was hidden under a durable intent.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Hide(RecoveryOwner owner, RecoveryWindowIdentity window, IRecoveryJournalPlatform platform) => Locked(() =>
    {
        var entry = Read();
        if (entry is null || entry.Value.Owner != owner)
        {
            return false;
        }

        var index = Array.IndexOf(entry.Value.Windows, window);
        if (index < 0 || !platform.Matches(window) || !platform.SetVisible(window, false))
        {
            return false;
        }

        using var stream = new FileStream(_path, FileMode.Open, FileAccess.Write, FileShare.None, 1, FileOptions.WriteThrough);
        stream.Position = JournalHeaderBytes + ((long)index * JournalEntryBytes) + JournalEntryBytes - 1;
        stream.WriteByte(1);
        stream.Flush(true);
        return true;
    });

    /// <summary>Restores a dead owner's exact surfaces; never overwrites a live or foreign session.</summary>
    /// <param name="platform">The lifetime and visibility adapter.</param>
    /// <returns>Whether no unresolved stale transaction remains.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Recover(IRecoveryJournalPlatform platform) => Restore(platform, null) == ReplayResult.Complete;

    /// <summary>Revokes the exact current host transaction, including a hung live host.</summary>
    /// <param name="platform">The lifetime and visibility adapter.</param>
    /// <param name="owner">The exact owner authorized by the guard handshake.</param>
    /// <returns>Whether the owned transaction was completely restored.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool RestoreOwned(IRecoveryJournalPlatform platform, RecoveryOwner owner) => Restore(platform, owner) == ReplayResult.Complete;

    /// <summary>Asks an armed guard to release the desktop independently of the UI message pump.</summary>
    /// <param name="timeout">Maximum acknowledgement wait in milliseconds.</param>
    /// <returns>Whether the guard finished or no live listener existed.</returns>
    internal bool RequestReveal(int timeout)
    {
        if (!EventWaitHandle.TryOpenExisting(RequestName, out var request))
        {
            return true;
        }

        using (request)
        {
            if (!EventWaitHandle.TryOpenExisting(CompletionName, out var completed))
            {
                _ = request.Set();
                return false;
            }

            using (completed)
            {
                _ = request.Set();
                return completed.WaitOne(timeout);
            }
        }
    }

    /// <summary>Publishes the shared marker with a new durable transaction under the same mutex.</summary>
    /// <param name="owner">The exact host lifetime.</param>
    /// <param name="windows">The original visible taskbars.</param>
    /// <param name="snapshot">Shared recovery state when a guard is active.</param>
    /// <returns>Whether the intent was durably prepared.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool Prepare(RecoveryOwner owner, IReadOnlyList<RecoveryWindowIdentity> windows, GuardSnapshot? snapshot) => Locked(() =>
    {
        if (File.Exists(_path) || !ValidOwner(owner) || windows.Count is 0 or > RecoveryConstants.MaximumTaskbars)
        {
            return false;
        }

        foreach (var window in windows)
        {
            if (!ValidWindow(window) || window.Explorer.SessionId != owner.SessionId)
            {
                return false;
            }
        }

        Save(owner, windows);
        if (snapshot is not null)
        {
            snapshot.Pending = true;
        }

        return true;
    });

    /// <summary>Restores survivors in reverse order and retains unresolved intents.</summary>
    /// <param name="platform">The OS adapter.</param>
    /// <param name="authorizedOwner">The exact live owner, or null for stale recovery.</param>
    /// <param name="snapshot">The independently retained identities and shared intent flag.</param>
    /// <returns>Whether recovery completed without touching an unrelated owner.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ReplayResult Restore(IRecoveryJournalPlatform platform, RecoveryOwner? authorizedOwner, GuardSnapshot? snapshot = null) => Locked(() =>
    {
        var entry = Read();
        if (entry is null)
        {
            if (snapshot is not { Pending: true })
            {
                return ReplayResult.Complete;
            }

            // Both peers keep their own verified identities until one completes the restore.
            entry = (snapshot.Owner, snapshot.Windows);
        }

        var (owner, windows) = entry.Value;
        if (owner.SessionId != platform.SessionId || (authorizedOwner.HasValue ? authorizedOwner.Value != owner : platform.IsAlive(owner)))
        {
            return ReplayResult.Denied;
        }

        var complete = true;
        for (var index = windows.Length - 1; index >= 0; index--)
        {
            var window = windows[index];
            if (platform.Matches(window))
            {
                complete &= platform.SetVisible(window, true);
            }
            else if (!platform.IsGone(window))
            {
                complete = false;
            }
        }

        if (complete)
        {
            if (snapshot is not null)
            {
                snapshot.Pending = false;
            }

            File.Delete(_path);
        }

        return complete ? ReplayResult.Complete : ReplayResult.Pending;
    });

    /// <summary>Validates process identities independently of PID reuse.</summary>
    /// <param name="owner">The identity to validate.</param>
    /// <returns>Whether the owner fields are bounded and meaningful.</returns>
    private static bool ValidOwner(RecoveryOwner owner) => owner.ProcessId > 0 && owner.CreationTicks > 0 && owner.SessionId >= 0;

    /// <summary>Validates the narrow visibility-operation schema.</summary>
    /// <param name="window">The identity to validate.</param>
    /// <returns>Whether the entry can represent an originally visible taskbar.</returns>
    private static bool ValidWindow(in RecoveryWindowIdentity window) => window.Handle > 0 && ValidOwner(window.Explorer);

    /// <summary>Reads bounded identities and completion markers from the fixed journal schema.</summary>
    /// <param name="reader">The journal reader.</param>
    /// <param name="owner">The validated transaction owner.</param>
    /// <param name="count">The validated entry count.</param>
    /// <returns>The validated taskbar identities.</returns>
    /// <exception cref="InvalidDataException">Thrown when <c>!ValidWindow(window) || window.Explorer.SessionId != owner.SessionId</c>.</exception>
    private static RecoveryWindowIdentity[] ReadWindows(BinaryReader reader, RecoveryOwner owner, int count)
    {
        var windows = new RecoveryWindowIdentity[count];
        for (var index = 0; index < count; index++)
        {
            var window = new RecoveryWindowIdentity(reader.ReadInt64(), new(reader.ReadInt32(), reader.ReadInt64(), reader.ReadInt32()), reader.ReadBoolean());
            if (!ValidWindow(window) || window.Explorer.SessionId != owner.SessionId)
            {
                throw new InvalidDataException("Invalid recovery taskbar identity.");
            }

            windows[index] = window;
            if (reader.ReadByte() > 1)
            {
                throw new InvalidDataException("Invalid recovery completion marker.");
            }
        }

        return windows;
    }

    /// <summary>Reads the fixed schema after applying file length and entry bounds.</summary>
    /// <returns>The recorded transaction, or null when no transaction exists.</returns>
    /// <exception cref="InvalidDataException">Thrown when <c>stream.Length &gt; MaximumBytes</c>.</exception>
    private (RecoveryOwner Owner, RecoveryWindowIdentity[] Windows)? Read()
    {
        if (!File.Exists(_path))
        {
            return null;
        }

        using var stream = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length > MaximumBytes)
        {
            throw new InvalidDataException("Recovery journal exceeds its bound.");
        }

        using var reader = new BinaryReader(stream);
        if (reader.ReadInt32() != Magic)
        {
            throw new InvalidDataException("Unsupported recovery journal schema.");
        }

        var owner = new RecoveryOwner(reader.ReadInt32(), reader.ReadInt64(), reader.ReadInt32());
        var count = reader.ReadInt32();
        if (!ValidOwner(owner) || count is <= 0 or > RecoveryConstants.MaximumTaskbars)
        {
            throw new InvalidDataException("Invalid recovery journal owner or entry count.");
        }

        var windows = ReadWindows(reader, owner, count);
        if (stream.Position != stream.Length)
        {
            throw new InvalidDataException("Recovery journal contains trailing data.");
        }

        return (owner, windows);
    }

    /// <summary>Atomically installs a flushed intent log, leaving an interrupted staging file inert.</summary>
    /// <param name="owner">The host identity.</param>
    /// <param name="windows">The allowlisted original surface identities.</param>
    private void Save(RecoveryOwner owner, IReadOnlyList<RecoveryWindowIdentity> windows)
    {
        _ = Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var staging = $"{_path}.pending";
        using (var stream = new FileStream(staging, FileMode.Create, FileAccess.Write, FileShare.None, MaximumBytes, FileOptions.WriteThrough))
        {
            using var writer = new BinaryWriter(stream, Encoding.UTF8, true);
            writer.Write(Magic);
            writer.Write(owner.ProcessId);
            writer.Write(owner.CreationTicks);
            writer.Write(owner.SessionId);
            writer.Write(windows.Count);
            foreach (var window in windows)
            {
                writer.Write(window.Handle);
                writer.Write(window.Explorer.ProcessId);
                writer.Write(window.Explorer.CreationTicks);
                writer.Write(window.Explorer.SessionId);
                writer.Write(window.Secondary);
                writer.Write(false);
            }

            writer.Flush();
            stream.Flush(true);
        }

        File.Move(staging, _path, false);
    }

    /// <summary>Serializes process-local and guard operations and accepts abandoned ownership.</summary>
    /// <typeparam name="T">The operation status, with a default value indicating pending or unsuccessful work.</typeparam>
    /// <param name="operation">The bounded journal operation.</param>
    /// <returns>The operation result.</returns>
    private T Locked<T>(Func<T> operation)
        where T : struct
    {
        using var mutex = new Mutex(false, _mutexName);
        var acquired = false;
        try
        {
            acquired = mutex.WaitOne(RecoveryConstants.GuardExitMilliseconds);
        }
        catch (AbandonedMutexException)
        {
            acquired = true;
        }

        if (!acquired)
        {
            return default;
        }

        try
        {
            return operation();
        }
        finally
        {
            mutex.ReleaseMutex();
        }
    }
}
