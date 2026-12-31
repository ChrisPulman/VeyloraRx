// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Diagnostics;
using System.Globalization;
using System.IO.MemoryMappedFiles;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace VeyloraRx.Recovery;

/// <summary>Windows recovery implementation with no persistent preference changes.</summary>
[System.Diagnostics.DebuggerDisplay("WindowsRecoveryPlatform: {IsGuardAlive}")]
public sealed class WindowsRecoveryPlatform : IRecoveryHost
{
    /// <summary>Coordinates durable visibility intents with the independent guard.</summary>
    private readonly RecoveryJournal _journal;

    /// <summary>Validates process lifetime identity for recovery mutations.</summary>
    private readonly IRecoveryJournalPlatform _journalPlatform;

    /// <summary>Records the exact host process lifetime.</summary>
    private readonly RecoveryOwner _owner;

    /// <summary>Holds replaceable native process and window boundaries.</summary>
    private readonly RecoveryNativeOperations _operations;

    /// <summary>Tracks guard for this recovery session.</summary>
    private Process? _guard;

    /// <summary>Tracks release for this recovery session.</summary>
    private EventWaitHandle? _release;

    /// <summary>Holds the handshake view and a private copy of the accepted identities.</summary>
    private GuardSnapshot? _snapshot;

    /// <summary>Tracks whether this instance owns a durable visibility transaction.</summary>
    private bool _transactionPrepared;

    /// <summary>Initializes a new instance of the <see cref="WindowsRecoveryPlatform"/> class.</summary>
    public WindowsRecoveryPlatform()
        : this(new(WindowsRecoveryJournalPlatform.JournalPath), new WindowsRecoveryJournalPlatform())
    {
    }

    /// <summary>Initializes a new instance of the <see cref="WindowsRecoveryPlatform"/> class with isolated journal dependencies.</summary>
    /// <param name="journal">The trusted bounded journal location.</param>
    /// <param name="journalPlatform">The identity and visibility adapter.</param>
    public WindowsRecoveryPlatform(RecoveryJournal journal, IRecoveryJournalPlatform journalPlatform)
        : this(journal, journalPlatform, RecoveryNativeOperations.Default)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="WindowsRecoveryPlatform"/> class with replaceable native boundaries.</summary>
    /// <param name="journal">The durable intent journal.</param>
    /// <param name="journalPlatform">The exact identity and visibility adapter.</param>
    /// <param name="operations">The native process and window operations.</param>
    public WindowsRecoveryPlatform(RecoveryJournal journal, IRecoveryJournalPlatform journalPlatform, RecoveryNativeOperations operations)
    {
        ArgumentNullException.ThrowIfNull(operations);
        _operations = operations;
        _owner = operations.Owner();
        ArgumentNullException.ThrowIfNull(journal);
        ArgumentNullException.ThrowIfNull(journalPlatform);
        _journal = journal;
        _journalPlatform = journalPlatform;
    }

    /// <inheritdoc/>
    public bool IsGuardAlive => GuardProcessAlive && !_release!.WaitOne(0) && SnapshotMatchesExplorer();

    /// <summary>Gets whether the independently owned guard process is still running.</summary>
    private bool GuardProcessAlive => _guard is not null && _operations.ProcessAlive(_guard);

    /// <summary>Ensures Explorer availability without constructing an ownership transaction.</summary>
    /// <returns>Whether the Windows shell is available.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool EnsureExplorerAvailable() => EnsureExplorerAvailable(RecoveryNativeOperations.Default);

    /// <summary>Applies Explorer availability policy through replaceable native boundaries.</summary>
    /// <param name="operations">The process and availability operations.</param>
    /// <returns>Whether Explorer became available within its bounded deadline.</returns>
    public static bool EnsureExplorerAvailable(RecoveryNativeOperations operations)
    {
        if (operations.ShellWindow() != 0)
        {
            return true;
        }

        try
        {
            using var explorer = operations.StartProcess(new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe")) { UseShellExecute = false });

            for (int attempt = 0; attempt < RecoveryConstants.PollMilliseconds; attempt++)
            {
                if (operations.ShellWindow() != 0)
                {
                    return true;
                }

                operations.Delay(RecoveryConstants.ExplorerPollMilliseconds);
            }

            return false;
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException or UnauthorizedAccessException or IOException)
        {
            Trace.TraceWarning("Explorer startup failed ({0})", error.HResult);
            return false;
        }
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool EnsureExplorer() => EnsureExplorerAvailable(_operations);

    /// <inheritdoc/>
    public bool ArmGuard(nint hostWindow, uint revealMessage)
    {
        if (GuardProcessAlive && _release is not null && !_release.WaitOne(0))
        {
            return IsGuardAlive;
        }

        if (_transactionPrepared || !PreviousGuardStopped())
        {
            return false;
        }

        CloseGuard();
        if (!_journal.Recover(_journalPlatform))
        {
            return false;
        }

        var token = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(RecoveryConstants.TokenBytes));
        using var snapshot = MemoryMappedFile.CreateNew($"Local\\VeyloraRx.Snapshot.{token}", RecoveryConstants.SnapshotBytes);
        using var ready = new EventWaitHandle(false, EventResetMode.ManualReset, $"Local\\VeyloraRx.Ready.{token}");
        _release = new(false, EventResetMode.ManualReset, $"Local\\VeyloraRx.Release.{token}");
        var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, CreateNoWindow = true };
        start.ArgumentList.Add("--guard");
        start.ArgumentList.Add(Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
        start.ArgumentList.Add(hostWindow.ToInt64().ToString(CultureInfo.InvariantCulture));
        start.ArgumentList.Add(revealMessage.ToString(CultureInfo.InvariantCulture));
        start.ArgumentList.Add(token);
        _guard = _operations.StartProcess(start);
        if (!_operations.WaitForReady(ready) || !GuardProcessAlive)
        {
            return false;
        }

        _snapshot = new(snapshot, _owner);
        return _snapshot.Accept(_operations);
    }

    /// <inheritdoc/>
    public bool TakeOver()
    {
        if (!IsGuardAlive)
        {
            return false;
        }

        var identities = _snapshot!.Windows;
        if (!_journal.Prepare(_owner, identities, _snapshot))
        {
            return false;
        }

        _transactionPrepared = true;

        foreach (var identity in identities)
        {
            if (!GuardProcessAlive || _release!.WaitOne(0) || !_journal.Hide(_owner, identity, _journalPlatform))
            {
                return false;
            }
        }

        return IsGuardAlive;
    }

    /// <inheritdoc/>
    public void Reveal(nint hostWindow)
    {
        _release?.Set();
        try
        {
            if (_transactionPrepared)
            {
                var outcome = _journal.Restore(_journalPlatform, _owner, _snapshot);
                _transactionPrepared = outcome != ReplayResult.Complete;
                if (outcome == ReplayResult.Pending)
                {
                    _operations.RestoreSnapshot(_journalPlatform, _snapshot!.Windows);
                }
            }
        }
        catch (InvalidDataException)
        {
            _operations.RestoreSnapshot(_journalPlatform, _snapshot!.Windows);
            throw;
        }
        catch (IOException)
        {
            _operations.RestoreSnapshot(_journalPlatform, _snapshot!.Windows);
            throw;
        }
        catch (UnauthorizedAccessException)
        {
            _operations.RestoreSnapshot(_journalPlatform, _snapshot!.Windows);
            throw;
        }
        finally
        {
            _operations.HideHost(hostWindow);
            _ = EnsureExplorer();
        }
    }

    /// <summary>Restores genuine Explorer taskbars when no previous in-memory owner survives.</summary>
    /// <returns>Whether Explorer is available after recovery.</returns>
    public bool RestoreExplorer()
    {
        var complete = false;
        try
        {
            var acknowledged = _journal.RequestReveal(RecoveryConstants.GuardExitMilliseconds);
            var restored = _journal.Recover(_journalPlatform);
            complete = acknowledged && restored;
        }
        catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            Trace.TraceWarning("Windows recovery was incomplete ({0})", error.HResult);
        }

        // Always attempt shell repair, even with a malformed journal.
        return EnsureExplorer() && complete;
    }

    /// <summary>Releases owned process and synchronization handles.</summary>
    public void Dispose()
    {
        try
        {
            if (_guard is not null || _release is not null || _transactionPrepared)
            {
                Reveal(0);
            }
        }
        finally
        {
            CloseGuard();
        }
    }

    /// <summary>Checks for an existing Explorer process in the current interactive session.</summary>
    /// <returns>Whether starting another Explorer process would be unnecessary.</returns>
    internal static bool ExplorerExistsInSession()
    {
        using var current = Process.GetCurrentProcess();
        var processes = Process.GetProcessesByName("explorer");
        var exists = false;
        foreach (var process in processes)
        {
            using (process)
            {
                exists |= process.SessionId == current.SessionId;
            }
        }

        return exists;
    }

    /// <summary>Releases the previous handshake, including any partially accepted snapshot.</summary>
    private void CloseGuard()
    {
        _guard?.Dispose();
        _release?.Dispose();
        _snapshot?.Dispose();
        _guard = null;
        _release = null;
        _snapshot = null;
    }

    /// <summary>Detects Explorer restart or window-handle replacement before further ownership.</summary>
    /// <returns>Whether every captured handle still belongs to the current Explorer.</returns>
    private bool SnapshotMatchesExplorer()
    {
        if (_snapshot is not { Windows.Length: > 0 })
        {
            return false;
        }

        foreach (var taskbar in _snapshot.Windows)
        {
            if (!_operations.IsTaskbar((nint)taskbar.Handle))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Bounds the previous independent guard's orderly shutdown.</summary>
    /// <returns>Whether a new guard may acquire the emergency hotkey.</returns>
    private bool PreviousGuardStopped() => !GuardProcessAlive || _operations.WaitForExit(_guard!, RecoveryConstants.GuardExitMilliseconds);
}
