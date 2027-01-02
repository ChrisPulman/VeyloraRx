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

    /// <summary>Prevents a queued exit callback from using a retired handshake or a later guard.</summary>
    private readonly Lock _guardLifetime = new();

    /// <summary>Identifies the host window to withdraw if the guard cannot do so.</summary>
    private nint _hostWindow;

    /// <summary>Tracks guard for this recovery session.</summary>
    private Process? _guard;

    /// <summary>Tracks release for this recovery session.</summary>
    private EventWaitHandle? _release;

    /// <summary>Revokes local permission to hide even if the release event cannot be signalled.</summary>
    private volatile bool _revoked;

    /// <summary>Holds the handshake view and a private copy of the accepted identities.</summary>
    private GuardSnapshot? _snapshot;

    /// <summary>Prevents reuse of strip handles until the exit worker returns from Explorer.</summary>
    private volatile bool _releasingReservations;

    /// <summary>Tracks whether this instance owns a durable visibility transaction.</summary>
    private volatile bool _transactionPrepared;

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
    public bool IsGuardAlive => HasGuardLease && SnapshotMatchesExplorer();

    /// <inheritdoc/>
    public bool HasGuardLease => !_revoked && GuardProcessAlive && !_release!.WaitOne(0);

    /// <summary>Gets whether the independently owned guard process is still running.</summary>
    private bool GuardProcessAlive => _guard is not null && _operations.ProcessAlive(_guard);

    /// <summary>Ensures Explorer availability without constructing an ownership transaction.</summary>
    /// <returns>Whether the Windows shell is available.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool EnsureExplorerAvailable() => EnsureExplorerAvailable(RecoveryNativeOperations.Default);

    /// <summary>Applies Explorer availability policy through replaceable native boundaries.</summary>
    /// <param name="operations">The process and availability operations.</param>
    /// <returns>Whether Explorer became available within its bounded deadline.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool EnsureExplorerAvailable(RecoveryNativeOperations operations) => EnsureExplorerAvailable(operations, false);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool EnsureExplorer() => EnsureExplorerAvailable(_operations);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool ArmGuard(nint hostWindow, uint revealMessage) => ArmGuard(hostWindow, revealMessage, null);

    /// <inheritdoc/>
    public bool ArmGuard(nint hostWindow, uint revealMessage, WaitHandle? revealRequest)
    {
        if (HasGuardLease)
        {
            return IsGuardAlive;
        }

        if (!PreviousGuardStopped())
        {
            return false;
        }

        if (_transactionPrepared)
        {
            if (!_journal.ReplayWithFallback(_journalPlatform, _owner, _snapshot, _operations))
            {
                return false;
            }

            _transactionPrepared = false;
        }

        if (!PrepareHandshake())
        {
            return false;
        }

        var token = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(RecoveryConstants.TokenBytes));
        using var snapshot = MemoryMappedFile.CreateNew($"Local\\VeyloraRx.Snapshot.{token}", RecoveryConstants.SnapshotBytes);
        using var ready = new EventWaitHandle(false, EventResetMode.ManualReset, $"Local\\VeyloraRx.Ready.{token}");
        _release = new(false, EventResetMode.ManualReset, $"Local\\VeyloraRx.Release.{token}");
        _revoked = false;
        var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, CreateNoWindow = true };
        start.ArgumentList.Add("--guard");
        start.ArgumentList.Add(Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
        start.ArgumentList.Add(hostWindow.ToInt64().ToString(CultureInfo.InvariantCulture));
        start.ArgumentList.Add(revealMessage.ToString(CultureInfo.InvariantCulture));
        start.ArgumentList.Add(token);
        _guard = _operations.StartProcess(start);
        if (_guard is null || !_operations.AwaitGuard(_guard, _release, ready, revealRequest) || !GuardProcessAlive)
        {
            return false;
        }

        _snapshot = new(snapshot, _owner);
        if (!_snapshot.Accept(_operations))
        {
            return false;
        }

        // Register before the first visibility intent. An exited process also signals
        // the wait if it died between readiness and event registration.
        _hostWindow = hostWindow;
        _guard.Exited += GuardExited;
        _guard.EnableRaisingEvents = true;
        return IsGuardAlive;
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TakeOver() => TakeOver(null);

    /// <inheritdoc/>
    public bool TakeOver(WaitHandle? revealRequest)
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

        Func<bool> canHide = () => HasGuardLease && revealRequest?.WaitOne(0) != true;
        foreach (var identity in identities)
        {
            if (!_journal.Hide(_owner, identity, _journalPlatform, canHide, _snapshot))
            {
                return false;
            }
        }

        return IsGuardAlive && revealRequest?.WaitOne(0) != true;
    }

    /// <inheritdoc/>
    public void Reveal(nint hostWindow)
    {
        RevokeGuard();
        try
        {
            if (_transactionPrepared)
            {
                var outcome = _journal.Restore(_journalPlatform, _owner, _snapshot, native: _operations);
                _transactionPrepared = outcome != ReplayResult.Complete;
                if (outcome == ReplayResult.Pending)
                {
                    _journal.RestoreFallback(_journalPlatform, _snapshot, _operations);
                }
            }
        }
        catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            _journal.RestoreFallback(_journalPlatform, _snapshot, _operations);
            throw;
        }
        finally
        {
            WithdrawHost(hostWindow);
        }
    }

    /// <summary>Restores genuine Explorer taskbars when no previous in-memory owner survives.</summary>
    /// <returns>Whether Explorer is available after recovery.</returns>
    public bool RestoreExplorer()
    {
        var complete = false;
        try
        {
            var acknowledged = RequestGuardReveal();
            var restored = _journal.RecoverShell(_journalPlatform, _operations);
            if (restored == ReplayResult.AwaitingPrimary)
            {
                return false;
            }

            complete = acknowledged && restored == ReplayResult.Complete;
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

    /// <summary>Checks both Explorer and any primary taskbar the guard originally captured.</summary>
    /// <param name="operations">The process and availability operations.</param>
    /// <param name="requirePrimary">Whether recovery requires a visible primary taskbar.</param>
    /// <returns>Whether the requested surfaces appeared within one shared deadline.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool EnsureExplorerAvailable(RecoveryNativeOperations operations, bool requirePrimary) =>
        EnsureExplorerAvailable(operations, requirePrimary, null);

    /// <summary>Revokes a lost guard without relying on the desktop timer or dispatch queue.</summary>
    /// <param name="sender">The process object that owns this specific handshake.</param>
    /// <param name="args">Process exit notification.</param>
    internal void GuardExited(object? sender, EventArgs args)
    {
        RecoveryWindowIdentity[]? retired = null;
        var withdraw = false;
        var requirePrimary = false;
        var available = false;
        try
        {
            lock (_guardLifetime)
            {
                if (_guard is null || !ReferenceEquals(sender, _guard))
                {
                    return;
                }

                RevokeGuard();
                if (!_transactionPrepared)
                {
                    return;
                }

                withdraw = true;
                requirePrimary = _snapshot!.IncludesPrimary;
                try
                {
                    _ = _journal.ReplayWithFallback(_journalPlatform, _owner, _snapshot, _operations, (_, windows) => retired = windows);
                }
                finally
                {
                    _operations.HideHost(_hostWindow);
                }
            }
        }
        finally
        {
            if (withdraw)
            {
                available = EnsureExplorerAvailable(_operations, retired is not null || requirePrimary, (this, sender));
            }
        }

        bool pending;
        lock (_guardLifetime)
        {
            if (!ReferenceEquals(sender, _guard))
            {
                return;
            }

            if (available && retired is not null)
            {
                _ = _journal.CompleteGuardReplay(_journalPlatform, _operations, _owner, retired, _snapshot);
            }

            pending = _snapshot!.Pending;
        }

        if (pending)
        {
            RetryGuardExit(sender);
        }

        RestoreWorkArea(sender);
    }

    /// <summary>Checks shell availability until the original handshake is retired or the budget expires.</summary>
    /// <param name="operations">Native shell observations and launch operations.</param>
    /// <param name="requirePrimary">Whether a visible primary taskbar is required.</param>
    /// <param name="lease">Optional guard generation for an exit callback.</param>
    /// <returns>Whether the shell was ready for this generation.</returns>
    private static bool EnsureExplorerAvailable(RecoveryNativeOperations operations, bool requirePrimary, (WindowsRecoveryPlatform Host, object? Guard)? lease)
    {
        try
        {
            return WaitForShell(operations, requirePrimary, lease);
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException or UnauthorizedAccessException or IOException)
        {
            Trace.TraceWarning("Explorer startup failed ({0})", error.HResult);
            return false;
        }
    }

    /// <summary>Shares a single poll budget across shell and primary taskbar discovery.</summary>
    /// <param name="operations">The native observation boundaries.</param>
    /// <param name="requirePrimary">Whether a primary taskbar was originally visible.</param>
    /// <param name="lease">Optional guard generation checked on every poll.</param>
    /// <returns>Whether the shell was ready by the final check.</returns>
    private static bool WaitForShell(RecoveryNativeOperations operations, bool requirePrimary, (WindowsRecoveryPlatform Host, object? Guard)? lease)
    {
        var budget = new LaunchBudget();
        var remaining = RecoveryConstants.ExplorerPollCount;
        Process? explorer = null;
        try
        {
            while (true)
            {
                bool ready;
                if (lease is { } current)
                {
                    // Never sleep under the lifetime lock or launch Explorer for a retired guard.
                    lock (current.Host._guardLifetime)
                    {
                        if (!ReferenceEquals(current.Guard, current.Host._guard))
                        {
                            return false;
                        }

                        ready = budget.Poll(operations, requirePrimary, remaining, ref explorer);
                    }
                }
                else
                {
                    ready = budget.Poll(operations, requirePrimary, remaining, ref explorer);
                }

                if (ready)
                {
                    return true;
                }

                if (remaining == 0)
                {
                    return false;
                }

                remaining--;
                operations.Delay(RecoveryConstants.ExplorerPollMilliseconds);
            }
        }
        finally
        {
            explorer?.Dispose();
        }
    }

    /// <summary>Withdraws local permission first so a failed notification cannot interrupt host repair.</summary>
    private void RevokeGuard()
    {
        _revoked = true;
        if (_release is not { } release)
        {
            return;
        }

        try
        {
            _operations.ReleaseGuard(release);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or ObjectDisposedException)
        {
            Trace.TraceWarning("Guard release failed ({0}). Continuing host recovery.", error.HResult);
        }
    }

    /// <summary>Keeps an unavailable event from preventing independent dead-owner journal replay.</summary>
    /// <returns>Whether the guard acknowledged or no listener existed.</returns>
    private bool RequestGuardReveal()
    {
        try
        {
            return _journal.RequestReveal(RecoveryConstants.RepairTimeoutMilliseconds, _operations);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or WaitHandleCannotBeOpenedException)
        {
            Trace.TraceWarning("Guard notification failed ({0})", error.HResult);
            return false;
        }
    }

    /// <summary>Restores access even if the UI cannot dispatch its queued hide requests.</summary>
    /// <param name="sender">Exited process for this handshake.</param>
    private void RestoreWorkArea(object? sender)
    {
        nint host;
        lock (_guardLifetime)
        {
            if (!ReferenceEquals(sender, _guard) || !_journal.PeerRetired(_snapshot))
            {
                return;
            }

            host = _hostWindow;
            if (!_operations.HostWithdrawn(host, _owner.ProcessId))
            {
                RecoveryGuard.PrioritizeTaskbars(_snapshot, _journal, _journalPlatform, _operations.RaiseTaskbar);
            }

            // Fullscreen yield can hide every strip without returning its work area.
            _releasingReservations = true;
        }

        try
        {
            // Explorer may broadcast to our UI. Never hold the handshake lock across that call.
            _operations.RemoveReservations(host, _owner.ProcessId);
        }
        finally
        {
            _releasingReservations = false;
        }
    }

    /// <summary>Detaches the previous sender before checking for an outstanding native call.</summary>
    /// <returns>Whether the next takeover can safely reuse the desktop windows.</returns>
    private bool PrepareHandshake()
    {
        CloseGuard();
        return !_releasingReservations && _journal.RecoverShell(_journalPlatform, _operations) == ReplayResult.Complete;
    }

    /// <summary>Retries only while the original handshake still owns unresolved visibility intent.</summary>
    /// <param name="sender">Process object for the exited guard.</param>
    private void RetryGuardExit(object? sender)
    {
        // CloseGuard must be able to release the old mapping while this worker sleeps.
        for (var delay = RecoveryConstants.FirstReplayDelay; delay <= RecoveryConstants.LastReplayDelay; delay <<= 1)
        {
            _operations.Delay(delay);
            lock (_guardLifetime)
            {
                if (!ReferenceEquals(sender, _guard) || !_snapshot!.Pending)
                {
                    return;
                }

                if (_journal.RetryReplay(_journalPlatform, _snapshot, _operations) is ReplayResult.Complete or ReplayResult.Denied)
                {
                    return;
                }
            }
        }
    }

    /// <summary>Always checks for a missing Windows shell, including after failed host withdrawal.</summary>
    /// <param name="window">Owned host handle.</param>
    private void WithdrawHost(nint window)
    {
        try
        {
            _operations.HideHost(window);
        }
        finally
        {
            _ = EnsureExplorer();
        }
    }

    /// <summary>Releases the previous handshake, including any partially accepted snapshot.</summary>
    private void CloseGuard()
    {
        Process? guard;
        lock (_guardLifetime)
        {
            guard = _guard;
            _guard = null;
        }

        if (guard is not null)
        {
            guard.Exited -= GuardExited;
            guard.Dispose();
        }

        _release?.Dispose();
        _snapshot?.Dispose();
        _release = null;
        _snapshot = null;
    }

    /// <summary>Detects Explorer restart or window-handle replacement before further ownership.</summary>
    /// <returns>Whether every captured handle still belongs to the current Explorer.</returns>
    private bool SnapshotMatchesExplorer() =>
        _snapshot is { Windows.Length: > 0 } && GuardSnapshot.MatchesAll(_snapshot.Windows, _journalPlatform);

    /// <summary>Bounds the previous independent guard's orderly shutdown.</summary>
    /// <returns>Whether a new guard may acquire the emergency hotkey.</returns>
    private bool PreviousGuardStopped()
    {
        if (!GuardProcessAlive)
        {
            return true;
        }

        if (_revoked)
        {
            RevokeGuard();
        }

        return _operations.WaitForExit(_guard!, RecoveryConstants.GuardExitMilliseconds);
    }

    /// <summary>Tracks bounded launch attempts across polls without retaining native handles.</summary>
    private struct LaunchBudget
    {
        /// <summary>Limits successful process starts per repair.</summary>
        private const int MaximumLaunches = 2;

        /// <summary>Caps the backoff after a transient launch failure.</summary>
        private const int MaximumRetryPolls = 16;

        /// <summary>Number of successful launch requests.</summary>
        private int _launches;

        /// <summary>Whether a previous launch must hand off or exit before another can start.</summary>
        private bool _awaitingExit;

        /// <summary>Remaining budget at which to retry.</summary>
        private int _retryAt = RecoveryConstants.ExplorerPollCount;

        /// <summary>Next transient failure delay in polls.</summary>
        private int _retryPolls = 1;

        /// <summary>Initializes a new instance of the <see cref="LaunchBudget"/> struct.</summary>
        public LaunchBudget()
        {
        }

        /// <summary>Checks one shell observation and starts Explorer only when necessary.</summary>
        /// <param name="operations">The shell and launch boundaries.</param>
        /// <param name="requirePrimary">Whether to confirm a visible primary taskbar.</param>
        /// <param name="remaining">Remaining poll budget.</param>
        /// <param name="explorer">The caller-owned launch handle.</param>
        /// <returns>Whether this observation satisfies the request.</returns>
        internal bool Poll(RecoveryNativeOperations operations, bool requirePrimary, int remaining, ref Process? explorer)
        {
            const int HandoffPolls = 10;
            var shell = operations.ShellWindow();
            if (_launches < MaximumLaunches && shell == 0 && remaining <= _retryAt
                && (!_awaitingExit || UnconfirmedAfterHandoff(operations, explorer, remaining, ref shell)))
            {
                explorer?.Dispose();
                var attempt = StartExplorer(operations);
                explorer = attempt.Explorer;
                _awaitingExit = !attempt.Retry;
                if (attempt.Retry)
                {
                    // No process was created. Space retries within the original discovery deadline.
                    BackOff(remaining);
                }
                else
                {
                    _launches++;
                    _retryAt = remaining - HandoffPolls;
                    _retryPolls = 1;
                }

                shell = operations.ShellWindow();
            }

            if (shell != 0)
            {
                // A shell may disappear again before its primary taskbar becomes visible.
                _awaitingExit = false;
                _retryAt = remaining;
                _retryPolls = 1;
            }

            return operations.ShellReady(shell, requirePrimary);
        }

        /// <summary>Distinguishes retryable failures before process creation from a successful launch.</summary>
        /// <param name="operations">Explorer launch boundary.</param>
        /// <returns>Process handle if available and whether Windows reported a retryable startup error.</returns>
        private static (Process? Explorer, bool Retry) StartExplorer(RecoveryNativeOperations operations)
        {
            const int SharingViolation = 32;
            const int LockViolation = 33;
            const int Retry = 1237;
            try
            {
                return (operations.StartProcess(new(NativeMethods.ExplorerPath) { UseShellExecute = false }), false);
            }
            catch (System.ComponentModel.Win32Exception error) when (error.NativeErrorCode is SharingViolation or LockViolation or Retry)
            {
                Trace.TraceWarning("Transient Explorer launch failure ({0})", error.NativeErrorCode);
                return (null, true);
            }
        }

        /// <summary>Allows a normal shell handoff before retrying an early exit or a launch without a process handle.</summary>
        /// <param name="operations">Native process and shell checks.</param>
        /// <param name="explorer">First process started by this recovery attempt.</param>
        /// <param name="remaining">Polls left before the original deadline.</param>
        /// <param name="shell">Shell window rechecked at the handoff deadline.</param>
        /// <returns>Whether a second launch is warranted.</returns>
        private bool UnconfirmedAfterHandoff(RecoveryNativeOperations operations, Process? explorer, int remaining, ref nint shell)
        {
            try
            {
                if (explorer is not null && !operations.WaitForExit(explorer, 0))
                {
                    return false;
                }
            }
            catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException or UnauthorizedAccessException or IOException)
            {
                // An unreadable process handle is not evidence of exit. Keep polling the shell.
                Trace.TraceWarning("Explorer exit check failed ({0})", error.HResult);
                BackOff(remaining);
                shell = operations.ShellWindow();
                return false;
            }

            shell = operations.ShellWindow();
            return shell == 0;
        }

        /// <summary>Spaces failed native calls without delaying independent shell discovery.</summary>
        /// <param name="remaining">Polls left before the original deadline.</param>
        private void BackOff(int remaining)
        {
            _retryAt = remaining - _retryPolls;
            _retryPolls = Math.Min(MaximumRetryPolls, _retryPolls << 1);
        }
    }
}
