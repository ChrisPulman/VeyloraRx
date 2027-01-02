// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;

namespace VeyloraRx.Recovery;

/// <summary>Durable bounded intent log for reversible taskbar visibility, serialized across host and guard.</summary>
[System.Diagnostics.DebuggerDisplay("{_path}")]
public sealed partial class RecoveryJournal
{
    /// <summary>Identifies the allowlisted binary schema.</summary>
    private const int Magic = 0x46525831;

    /// <summary>Defines the fixed schema header length.</summary>
    private const int JournalHeaderBytes = 24;

    /// <summary>Defines the fixed schema surface entry length.</summary>
    private const int JournalEntryBytes = 26;

    /// <summary>Position of the count after the magic and host identity.</summary>
    private const int CountOffset = JournalHeaderBytes - sizeof(int);

    /// <summary>Position of the session after the process identifier and creation time.</summary>
    private const int SessionOffset = sizeof(int) + sizeof(long);

    /// <summary>The last two entry bytes hold the role and completion flags.</summary>
    private const int RoleOffset = JournalEntryBytes - 2;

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
        CounterName = $"{_mutexName}.Generation";
    }

    /// <summary>Gets the name of the generation counter retained by both live peers.</summary>
    internal string CounterName { get; }

    /// <summary>Gets the session-local request name specific to this journal.</summary>
    internal string RequestName => $"{_mutexName}.Reveal";

    /// <summary>Gets the session-local completion name specific to this journal.</summary>
    internal string CompletionName => $"{_mutexName}.Restored";

    /// <summary>Gets the signal for a guard that finished without confirming recovery.</summary>
    internal string IncompleteName => $"{_mutexName}.Incomplete";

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
    public bool Hide(RecoveryOwner owner, RecoveryWindowIdentity window, IRecoveryJournalPlatform platform) =>
        Hide(owner, window, platform, static () => true);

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

    /// <summary>Restores surviving taskbars and records whether a primary disappeared.</summary>
    /// <param name="platform">The identity and visibility adapter.</param>
    /// <param name="windows">Verified journal identities.</param>
    /// <param name="retiredPrimary">Whether an original primary has gone away.</param>
    /// <returns>Whether every recorded surface was restored or confirmed gone.</returns>
    internal static bool RestoreSurfaces(IRecoveryJournalPlatform platform, RecoveryWindowIdentity[] windows, out bool retiredPrimary)
    {
        var complete = true;
        var batch = (platform as ITaskbarReplay)?.Batch;
        Span<int> pending = stackalloc int[RecoveryConstants.MaximumTaskbars];
        var count = 0;
        retiredPrimary = false;
        for (var index = windows.Length - 1; index >= 0; index--)
        {
            var window = windows[index];
            try
            {
                if (platform.Matches(window))
                {
                    if (batch is null)
                    {
                        complete &= platform.SetVisible(window, true);
                    }
                    else if (batch.Post((nint)window.Handle, RecoveryConstants.ShowWithoutActivation))
                    {
                        pending[count] = index;
                        count++;
                    }
                    else if (platform.IsGone(window))
                    {
                        retiredPrimary |= !window.Secondary;
                    }
                    else
                    {
                        complete = false;
                    }
                }
                else if (platform.IsGone(window))
                {
                    retiredPrimary |= !window.Secondary;
                }
                else
                {
                    complete = false;
                }
            }
            catch (System.ComponentModel.Win32Exception error)
            {
                complete = false;
                System.Diagnostics.Trace.TraceWarning("Taskbar restoration failed ({0})", error.NativeErrorCode);
            }
        }

        return (batch is null || batch.Confirm(platform, windows, pending[..count], ref retiredPrimary)) && complete;
    }

    /// <summary>Hides one surface only while its matching durable transaction is still owned.</summary>
    /// <param name="owner">The exact transaction owner.</param>
    /// <param name="window">The recorded surface identity.</param>
    /// <param name="platform">The visibility and identity adapter.</param>
    /// <param name="canHide">Rechecks the guard lease and Reveal after acquiring the journal lock and validating identity.</param>
    /// <param name="snapshot">Independent taskbar identities from the guard handshake.</param>
    /// <returns>Whether the surface was hidden under a durable intent.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool Hide(RecoveryOwner owner, RecoveryWindowIdentity window, IRecoveryJournalPlatform platform, Func<bool> canHide, GuardSnapshot? snapshot = null) => Locked(() =>
    {
        if (Superseded(snapshot))
        {
            return false;
        }

        var entry = Read(out var damaged, out _);
        if (damaged || entry is null || entry.Value.Owner != owner || !AgreesWithSnapshot(entry.Value.Windows, snapshot))
        {
            return false;
        }

        var index = Array.IndexOf(entry.Value.Windows, window);
        if (index < 0 || !platform.Matches(window) || !canHide())
        {
            return false;
        }

        var hidden = platform.SetVisible(window, false);
        if (!canHide())
        {
            // A stalled host may have resumed after the guard already completed emergency replay.
            _ = platform.SetVisible(window, true);
            return false;
        }

        if (!hidden)
        {
            return false;
        }

        using var stream = new FileStream(_path, FileMode.Open, FileAccess.Write, FileShare.None, 1, FileOptions.WriteThrough);
        stream.Position = CompletionOffset(index);
        stream.WriteByte(1);
        stream.Flush(true);
        return true;
    });

    /// <summary>Asks an armed guard to release the desktop independently of the UI message pump.</summary>
    /// <param name="timeout">Maximum acknowledgement wait in milliseconds.</param>
    /// <returns>Whether the guard finished or no live listener existed.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool RequestReveal(int timeout) => RequestReveal(timeout, RecoveryNativeOperations.Default);

    /// <summary>Signals the acquired request even if the paired completion handle is inaccessible.</summary>
    /// <param name="timeout">Bounded acknowledgement deadline.</param>
    /// <param name="native">Guard event acquisition boundary.</param>
    /// <returns>True if no listener exists or the listener completed recovery.</returns>
    internal bool RequestReveal(int timeout, RecoveryNativeOperations native)
    {
        using var request = native.OpenEvent(RequestName);
        if (request is null)
        {
            return true;
        }

        using var completed = OpenOutcome(CompletionName);
        using var incomplete = OpenOutcome(IncompleteName);
        _ = request.Set();

        // Older guards publish only the success signal. A failure takes precedence if both are set.
        return completed is not null && (incomplete is null
            ? completed.WaitOne(timeout)
            : WaitHandle.WaitAny([incomplete, completed], timeout) == 1);

        EventWaitHandle? OpenOutcome(string name)
        {
            try
            {
                return native.OpenEvent(name);
            }
            catch
            {
                _ = request.Set();
                throw;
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
        var count = windows.Count;
        if (File.Exists(_path) || !ValidOwner(owner) || count is <= 0 or > RecoveryConstants.MaximumTaskbars)
        {
            return false;
        }

        Span<byte> bytes = stackalloc byte[MaximumBytes];
        var length = EncodeIntent(bytes, owner, windows, count, snapshot is not null);
        if (length == 0)
        {
            return false;
        }

        if (!Locked($"{_mutexName}.Admission", () => Reserve(snapshot), 0))
        {
            return false;
        }

        Save(bytes[..length]);
        if (snapshot is not null)
        {
            snapshot.Pending = true;
        }

        return true;
    });

    /// <summary>Waits outside the journal mutex for a replacement primary before retiring a stale transaction.</summary>
    /// <param name="platform">The identity and visibility adapter.</param>
    /// <param name="native">Shell discovery and startup operations.</param>
    /// <returns>The result of cold replay, including a missing replacement.</returns>
    internal ReplayResult RecoverShell(IRecoveryJournalPlatform platform, RecoveryNativeOperations native)
    {
        RecoveryOwner owner = default;
        RecoveryWindowIdentity[] captured = [];
        var result = RestoreWithRetry(platform, null, null, native, (prior, windows) =>
        {
            owner = prior;
            captured = windows;
        });
        return result == ReplayResult.AwaitingPrimary && WindowsRecoveryPlatform.EnsureExplorerAvailable(native, true)
            ? CommitReplacement(platform, native, owner, captured)
            : result;
    }

    /// <summary>Restores survivors in reverse order and retains unresolved intents.</summary>
    /// <param name="platform">The OS adapter.</param>
    /// <param name="authorizedOwner">The exact live owner, or null for stale recovery.</param>
    /// <param name="snapshot">The independently retained identities and shared intent flag.</param>
    /// <param name="deferPrimary">Captures a transaction requiring Explorer rediscovery after unlocking.</param>
    /// <param name="native">Immediate shell checks for a peer that cannot wait on the UI thread.</param>
    /// <param name="lockTimeout">Maximum wait to enter the journal for this pass.</param>
    /// <returns>Whether recovery completed without touching an unrelated owner.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ReplayResult Restore(
        IRecoveryJournalPlatform platform,
        RecoveryOwner? authorizedOwner,
        GuardSnapshot? snapshot = null,
        Action<RecoveryOwner, RecoveryWindowIdentity[]>? deferPrimary = null,
        RecoveryNativeOperations? native = null,
        int lockTimeout = RecoveryConstants.GuardExitMilliseconds) => Locked(
        () =>
        {
            if (Superseded(snapshot))
            {
                return ReplayResult.Denied;
            }

            var entry = ReadForReplay(authorizedOwner.HasValue, out var damaged);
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

            if (!AgreesWithSnapshot(windows, snapshot))
            {
                throw new InvalidDataException("Journal taskbars differ from the pending guard snapshot.");
            }

            if (!RestoreSurfaces(platform, windows, out var retiredPrimary))
            {
                return ReplayResult.Pending;
            }

            if (retiredPrimary && deferPrimary is not null)
            {
                deferPrimary(owner, windows);
                return ReplayResult.AwaitingPrimary;
            }

            if (retiredPrimary && (native is null || !native.PrimaryReady()))
            {
                return ReplayResult.AwaitingPrimary;
            }

            Retire(snapshot, damaged);
            return ReplayResult.Complete;
        },
        lockTimeout);

    /// <summary>Retries a pending replay from either surviving peer and falls back only to its verified snapshot.</summary>
    /// <param name="platform">The identity and visibility adapter.</param>
    /// <param name="owner">The lifetime confirmed by the guard handshake.</param>
    /// <param name="snapshot">The peer's copy of the original surfaces.</param>
    /// <param name="native">Independent visibility and retry operations.</param>
    /// <param name="deferPrimary">Optional guard continuation to run after shell availability is verified.</param>
    /// <returns>Whether the transaction has been fully retired.</returns>
    internal bool ReplayWithFallback(
        IRecoveryJournalPlatform platform,
        RecoveryOwner owner,
        GuardSnapshot? snapshot,
        RecoveryNativeOperations native,
        Action<RecoveryOwner, RecoveryWindowIdentity[]>? deferPrimary = null)
    {
        try
        {
            var outcome = RestoreWithRetry(platform, owner, snapshot, native, deferPrimary);
            if (outcome != ReplayResult.Pending)
            {
                return outcome == ReplayResult.Complete;
            }
        }
        catch (Exception error) when (IsReplayFailure(error))
        {
            System.Diagnostics.Trace.TraceWarning("Journal replay failed ({0})", error.HResult);
        }

        RestoreFallback(platform, snapshot, native);
        return false;
    }

    /// <summary>Confirms a pending snapshot was retired by the host during the guard's shell check.</summary>
    /// <param name="pending">Snapshot observed pending before replay, otherwise null.</param>
    /// <returns>Whether retirement belongs to this generation.</returns>
    internal bool PeerRetired(GuardSnapshot? pending) =>
        pending is { Pending: false } && !Superseded(pending);

    /// <summary>Gives a slow Explorer time to accept a show when the owner is unavailable.</summary>
    /// <param name="platform">Taskbar identity adapter.</param>
    /// <param name="snapshot">The failed parent's independently retained transaction.</param>
    /// <param name="native">Shell checks and bounded delays.</param>
    /// <returns>Whether the original surfaces and shell were verified.</returns>
    internal bool RetryWithoutHost(IRecoveryJournalPlatform platform, GuardSnapshot snapshot, RecoveryNativeOperations native)
    {
        for (var delay = RecoveryConstants.FirstReplayDelay; delay <= RecoveryConstants.LastReplayDelay; delay <<= 1)
        {
            // The new owner may hold the journal lock. This read can only cancel a retry.
            // Restore checks the generation again under the lock before touching Windows.
            if (Superseded(snapshot))
            {
                return false;
            }

            native.Delay(delay);
            var result = RetryReplay(platform, snapshot, native);
            if (result == ReplayResult.Denied)
            {
                return false;
            }

            if (result == ReplayResult.Complete)
            {
                return WindowsRecoveryPlatform.EnsureExplorerAvailable(native, snapshot.IncludesPrimary);
            }
        }

        return false;
    }

    /// <summary>Revalidates the generation without waiting behind a replacement owner.</summary>
    /// <param name="platform">Taskbar identity adapter.</param>
    /// <param name="snapshot">Surviving peer's independent capture.</param>
    /// <param name="native">Shell availability checks.</param>
    /// <returns>The replay outcome, retaining pending intent after transient errors.</returns>
    internal ReplayResult RetryReplay(IRecoveryJournalPlatform platform, GuardSnapshot snapshot, RecoveryNativeOperations native)
    {
        try
        {
            return Restore(platform, snapshot.Owner, snapshot, native: native, lockTimeout: 0);
        }
        catch (Exception error) when (IsReplayFailure(error))
        {
            System.Diagnostics.Trace.TraceWarning("Delayed taskbar replay failed ({0})", error.HResult);
            return ReplayResult.Pending;
        }
    }

    /// <summary>Serializes emergency visibility changes with admission of a replacement takeover.</summary>
    /// <param name="platform">Window identity boundary.</param>
    /// <param name="snapshot">Independent capture from the failed transaction.</param>
    /// <param name="native">Emergency visibility operations.</param>
    internal void RestoreFallback(IRecoveryJournalPlatform platform, GuardSnapshot? snapshot, RecoveryNativeOperations native)
    {
        if (snapshot is null)
        {
            return;
        }

        try
        {
            if (!Locked(RestoreCurrent, 0))
            {
                // Never acquire the journal mutex or read storage from the emergency path.
                _ = Locked($"{_mutexName}.Admission", Emergency, 0);
            }
        }
        catch (Exception error) when (IsReplayFailure(error))
        {
            // The surviving peer must still withdraw its host and retry pending intent.
            System.Diagnostics.Trace.TraceWarning("Emergency taskbar replay failed ({0})", error.HResult);
        }

        bool Emergency()
        {
            if (!snapshot.Pending || Superseded(snapshot))
            {
                return false;
            }

            native.RestoreSnapshot(platform, snapshot.Windows);
            return true;
        }

        bool RestoreCurrent()
        {
            if (!Superseded(snapshot) && CanRestoreSnapshot(snapshot))
            {
                native.RestoreSnapshot(platform, snapshot.Windows);
            }

            return true;
        }
    }

    /// <summary>Completes a guard-authorized replay after Explorer rediscovery.</summary>
    /// <param name="platform">Taskbar identity adapter.</param>
    /// <param name="native">Shell discovery operations.</param>
    /// <param name="owner">Original guard handshake owner.</param>
    /// <param name="captured">Identities validated under the mutex before the wait.</param>
    /// <param name="snapshot">Shared pending marker.</param>
    /// <returns>Whether the exact original transaction was retired.</returns>
    internal bool CompleteGuardReplay(IRecoveryJournalPlatform platform, RecoveryNativeOperations native, RecoveryOwner owner, RecoveryWindowIdentity[] captured, GuardSnapshot? snapshot)
    {
        try
        {
            return CommitReplacement(platform, native, owner, captured, true, snapshot) == ReplayResult.Complete;
        }
        catch (Exception error) when (IsReplayFailure(error))
        {
            System.Diagnostics.Trace.TraceWarning("Guard replacement verification failed ({0})", error.HResult);
            return false;
        }
    }

    /// <summary>Runs an operation while owning the specified session mutex.</summary>
    /// <typeparam name="T">Status returned by the operation.</typeparam>
    /// <param name="name">Journal or takeover admission mutex.</param>
    /// <param name="operation">Serialized operation.</param>
    /// <param name="timeout">Maximum wait in milliseconds.</param>
    /// <returns>The operation result or default when the mutex remains busy.</returns>
    private static T Locked<T>(string name, Func<T> operation, int timeout)
        where T : struct
    {
        using var mutex = new Mutex(false, name);
        var acquired = false;
        try
        {
            acquired = mutex.WaitOne(timeout);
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

    /// <summary>Limits emergency recovery to storage, format and native operation failures.</summary>
    /// <param name="error">Failure at the replay boundary.</param>
    /// <returns>Whether the independent snapshot can still be used.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsReplayFailure(Exception error) =>
        error is InvalidDataException or IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception;

    /// <summary>Rejects a changed taskbar list before acting on an otherwise valid journal.</summary>
    /// <param name="windows">Durable taskbar identities in capture order.</param>
    /// <param name="snapshot">Independent identities retained until the transaction is retired.</param>
    /// <returns>Whether all identities agree when a live transaction is pending.</returns>
    private static bool AgreesWithSnapshot(ReadOnlySpan<RecoveryWindowIdentity> windows, GuardSnapshot? snapshot) =>
        snapshot is not { Pending: true } || windows.SequenceEqual(snapshot.Windows);

    /// <summary>Reads one canonical binary flag from the durable record.</summary>
    /// <param name="value">Encoded flag.</param>
    /// <returns>The stored flag.</returns>
    /// <exception cref="InvalidDataException">A role or completion marker is malformed.</exception>
    private static bool ReadFlag(byte value)
    {
        if (value > 1)
        {
            throw new InvalidDataException("Invalid recovery taskbar flag.");
        }

        return value != 0;
    }

    /// <summary>Validates process identities independently of PID reuse.</summary>
    /// <param name="owner">The identity to validate.</param>
    /// <returns>Whether the owner fields are bounded and meaningful.</returns>
    private static bool ValidOwner(RecoveryOwner owner) => owner.ProcessId > 0 && owner.CreationTicks > 0 && owner.SessionId >= 0;

    /// <summary>Validates the narrow visibility-operation schema.</summary>
    /// <param name="window">The identity to validate.</param>
    /// <returns>Whether the entry can represent an originally visible taskbar.</returns>
    private static bool ValidWindow(in RecoveryWindowIdentity window) => window.Handle > 0 && ValidOwner(window.Explorer);

    /// <summary>Reads bounded identities and completion markers from the fixed journal schema.</summary>
    /// <param name="entries">Records after the header.</param>
    /// <param name="owner">The validated transaction owner.</param>
    /// <param name="count">The validated entry count.</param>
    /// <returns>The validated taskbar identities.</returns>
    /// <exception cref="InvalidDataException">Thrown when <c>!ValidWindow(window) || window.Explorer.SessionId != owner.SessionId</c>.</exception>
    private static RecoveryWindowIdentity[] ReadWindows(ReadOnlySpan<byte> entries, RecoveryOwner owner, int count)
    {
        var windows = new RecoveryWindowIdentity[count];
        for (var index = 0; index < count; index++)
        {
            var entry = entries.Slice(index * JournalEntryBytes, JournalEntryBytes);
            var window = new RecoveryWindowIdentity(BinaryPrimitives.ReadInt64LittleEndian(entry), ReadOwner(entry[sizeof(long)..]), ReadFlag(entry[RoleOffset]));
            if (!ValidWindow(window) || window.Explorer.SessionId != owner.SessionId)
            {
                throw new InvalidDataException("Invalid recovery taskbar identity.");
            }

            windows[index] = window;
            _ = ReadFlag(entry[^1]);
        }

        return windows;
    }

    /// <summary>Reads one process identity from a validated header or entry.</summary>
    /// <param name="bytes">Record starting at the process identifier.</param>
    /// <returns>The recorded process lifetime.</returns>
    private static RecoveryOwner ReadOwner(ReadOnlySpan<byte> bytes) =>
        new(BinaryPrimitives.ReadInt32LittleEndian(bytes), BinaryPrimitives.ReadInt64LittleEndian(bytes[sizeof(int)..]), BinaryPrimitives.ReadInt32LittleEndian(bytes[SessionOffset..]));

    /// <summary>Decodes the selected journal schema with the same identity bounds for both versions.</summary>
    /// <param name="bytes">Selected record.</param>
    /// <param name="guarded">Whether this is a fixed-size verified page.</param>
    /// <returns>Validated owner and original visibility intents.</returns>
    /// <exception cref="InvalidDataException">The schema, identities or record length are invalid.</exception>
    private static (RecoveryOwner Owner, RecoveryWindowIdentity[] Windows) ReadIntent(ReadOnlySpan<byte> bytes, bool guarded)
    {
        if (bytes.Length < JournalHeaderBytes || BinaryPrimitives.ReadInt32LittleEndian(bytes) != (guarded ? GuardedMagic : Magic))
        {
            throw new InvalidDataException("Unsupported recovery journal schema.");
        }

        var owner = ReadOwner(bytes[sizeof(int)..]);
        var count = BinaryPrimitives.ReadInt32LittleEndian(bytes[CountOffset..]);
        if (!ValidOwner(owner) || count is <= 0 or > RecoveryConstants.MaximumTaskbars)
        {
            throw new InvalidDataException("Invalid recovery journal owner or entry count.");
        }

        if (!guarded && bytes.Length != JournalHeaderBytes + (count * JournalEntryBytes))
        {
            throw new InvalidDataException("Recovery journal has an invalid record length.");
        }

        return (owner, ReadWindows(bytes[JournalHeaderBytes..], owner, count));
    }

    /// <summary>Rejects delayed peer operations once a new takeover has reserved this session.</summary>
    /// <param name="snapshot">Peer capture, when available.</param>
    /// <returns>Whether another generation has replaced this capture.</returns>
    private bool Superseded(GuardSnapshot? snapshot) =>
        snapshot is { Generation: not 0 } && snapshot.Counter(CounterName).ReadInt64(0) != snapshot.Generation;

    /// <summary>Advances the session generation before publishing intent. Never waits on file or window operations.</summary>
    /// <param name="snapshot">Current handshake, absent for legacy transactions.</param>
    /// <returns>Whether admission succeeded.</returns>
    private bool Reserve(GuardSnapshot? snapshot)
    {
        using var file = snapshot is null ? System.IO.MemoryMappedFiles.MemoryMappedFile.CreateOrOpen(CounterName, sizeof(long)) : null;
        using var temporary = file?.CreateViewAccessor(0, sizeof(long));
        var counter = temporary ?? snapshot!.Counter(CounterName);
        var previous = counter.ReadInt64(0);
        if (previous is < 0 or long.MaxValue)
        {
            return false;
        }

        var generation = previous + 1;
        counter.Write(0, generation);
        if (snapshot is not null)
        {
            snapshot.Generation = generation;
        }

        return true;
    }

    /// <summary>Checks for a superseding transaction while holding the journal mutex.</summary>
    /// <param name="snapshot">Peer capture made before takeover.</param>
    /// <returns>Whether the journal still matches or independent intent survives storage loss.</returns>
    private bool CanRestoreSnapshot(GuardSnapshot snapshot)
    {
        try
        {
            if (Read(out _, out var guarded) is { } current)
            {
                return current.Owner == snapshot.Owner && (!guarded || snapshot.Pending) && current.Windows.AsSpan().SequenceEqual(snapshot.Windows);
            }
        }
        catch (Exception error) when (IsReplayFailure(error))
        {
            System.Diagnostics.Trace.TraceWarning("Cannot recheck fallback journal ({0})", error.HResult);
        }

        return snapshot.Pending;
    }

    /// <summary>Retries transient visibility failures outside the lock, checking authority again on every pass.</summary>
    /// <param name="platform">Taskbar identity adapter.</param>
    /// <param name="owner">Verified live owner or null for orphan recovery.</param>
    /// <param name="snapshot">Optional cooperating peer.</param>
    /// <param name="native">Shell checks and bounded delay.</param>
    /// <param name="deferPrimary">Continuation for a retired primary.</param>
    /// <returns>The final replay outcome.</returns>
    private ReplayResult RestoreWithRetry(
        IRecoveryJournalPlatform platform,
        RecoveryOwner? owner,
        GuardSnapshot? snapshot,
        RecoveryNativeOperations native,
        Action<RecoveryOwner, RecoveryWindowIdentity[]>? deferPrimary)
    {
        // A live peer has independent intent and can repair visibility without waiting for disk I/O.
        var timeout = snapshot is { Pending: true } ? 0 : RecoveryConstants.GuardExitMilliseconds;
        var result = Restore(platform, owner, snapshot, deferPrimary, native, timeout);
        if (result != ReplayResult.Pending)
        {
            return result;
        }

        native.Delay(RecoveryConstants.PollMilliseconds);

        // Never queue behind a new owner on the retry.
        return Restore(platform, owner, snapshot, deferPrimary, native, 0);
    }

    /// <summary>Revalidates the transaction after the unlocked Explorer wait.</summary>
    /// <param name="platform">The identity adapter.</param>
    /// <param name="native">Shell discovery operations.</param>
    /// <param name="owner">Original process lifetime and session.</param>
    /// <param name="captured">Original taskbars in journal order.</param>
    /// <param name="authorized">Whether the guard verified the exact owner before waiting.</param>
    /// <param name="snapshot">Pending marker shared with the host.</param>
    /// <returns>Whether the same transaction can be retired.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private ReplayResult CommitReplacement(
        IRecoveryJournalPlatform platform,
        RecoveryNativeOperations native,
        RecoveryOwner owner,
        RecoveryWindowIdentity[] captured,
        bool authorized = false,
        GuardSnapshot? snapshot = null) =>
        Locked(() =>
        {
            if (Superseded(snapshot))
            {
                return ReplayResult.Denied;
            }

            var current = ReadForReplay(authorized, out var damaged);
            if (current.HasValue && (current.Value.Owner != owner || !current.Value.Windows.AsSpan().SequenceEqual(captured)))
            {
                return ReplayResult.Denied;
            }

            if (owner.SessionId != platform.SessionId || (!authorized && platform.IsAlive(owner)))
            {
                return ReplayResult.Denied;
            }

            if (!native.PrimaryReady())
            {
                return ReplayResult.AwaitingPrimary;
            }

            Retire(snapshot, damaged);
            return ReplayResult.Complete;
        });

    /// <summary>Clears durable evidence before releasing the shared fallback, under the journal mutex.</summary>
    /// <param name="snapshot">Shared pending marker, when available.</param>
    /// <param name="damaged">Retain a degraded record for diagnosis after successful cold recovery.</param>
    private void Retire(GuardSnapshot? snapshot, bool damaged)
    {
        if (damaged)
        {
            File.Move(_path, $"{_path}.damaged.{Guid.NewGuid():N}");
        }
        else
        {
            File.Delete(_path);
        }

        if (snapshot is not null)
        {
            snapshot.Pending = false;
        }
    }

    /// <summary>Reads the fixed schema after applying file length and entry bounds.</summary>
    /// <param name="damaged">Whether only one verified copy survives.</param>
    /// <param name="guarded">Whether the journal requires a matching live pending flag for fallback.</param>
    /// <returns>The recorded transaction, or null when no transaction exists.</returns>
    /// <exception cref="InvalidDataException">Thrown when <c>stream.Length &gt; MaximumBytes</c>.</exception>
    private (RecoveryOwner Owner, RecoveryWindowIdentity[] Windows)? Read(out bool damaged, out bool guarded)
    {
        guarded = false;
        damaged = false;
        using var stream = OpenIntent();
        if (stream is null)
        {
            return null;
        }

        var length = stream.Length;
        if (length > MaximumBytes)
        {
            throw new InvalidDataException("Recovery journal exceeds its bound.");
        }

        Span<byte> buffer = stackalloc byte[MaximumBytes];
        var bytes = buffer[..(int)length];
        stream.ReadExactly(bytes);
        guarded = bytes.Length >= PageBytes;
        return ReadIntent(guarded ? SelectPage(bytes, out damaged) : bytes, guarded);
    }

    /// <summary>Opens durable intent without a separate existence check.</summary>
    /// <returns>The reader, or null if the journal or its directory is missing.</returns>
    private FileStream? OpenIntent()
    {
        try
        {
            return new(_path, FileMode.Open, FileAccess.Read, FileShare.Read, 1);
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            // Only absence permits a no-op replay. Access and sharing failures must reach recovery.
            return null;
        }
    }

    /// <summary>Atomically installs a flushed intent log, leaving an interrupted staging file inert.</summary>
    /// <param name="bytes">Validated intent and any redundant copy.</param>
    private void Save(ReadOnlySpan<byte> bytes)
    {
        _ = Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var staging = $"{_path}.{Guid.NewGuid():N}.pending";
        using (var stream = new FileStream(staging, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.WriteThrough))
        {
            stream.Write(bytes);
            stream.Flush(true);
        }

        File.Move(staging, _path, false);
    }

    /// <summary>Serializes process-local and guard operations and accepts abandoned ownership.</summary>
    /// <typeparam name="T">The operation status, with a default value indicating pending or unsuccessful work.</typeparam>
    /// <param name="operation">The bounded journal operation.</param>
    /// <param name="timeout">Maximum wait in milliseconds.</param>
    /// <returns>The operation result.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private T Locked<T>(Func<T> operation, int timeout = RecoveryConstants.GuardExitMilliseconds)
        where T : struct => Locked(_mutexName, operation, timeout);
}
