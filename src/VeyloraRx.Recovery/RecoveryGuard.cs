// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.ComponentModel;
using System.Diagnostics;
using System.IO.MemoryMappedFiles;
using System.Runtime.CompilerServices;
using Microsoft.Win32.SafeHandles;
namespace VeyloraRx.Recovery;

/// <summary>Independent process and emergency-hotkey recovery loop.</summary>
public static class RecoveryGuard
{
    /// <summary>Caches the exact process lookup without repeated lazy delegate branches.</summary>
    private static readonly Func<int, Process> OwnerLookup = Process.GetProcessById;

    /// <summary>Reads native process module identity at a replaceable boundary.</summary>
    private static readonly Func<Process, ProcessModule?> OwnerModule = static process => process.MainModule;

    /// <summary>Runs only for the same-session parent HWND; returns nonzero if readiness failed.</summary>
    /// <param name="parentProcessId">The parentProcessId.</param>
    /// <param name="hostWindow">The hostWindow.</param>
    /// <param name="revealMessage">The revealMessage.</param>
    /// <param name="token">The token.</param>
    /// <returns>The operation result.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int Run(int parentProcessId, nint hostWindow, uint revealMessage, string token) => Run(parentProcessId, hostWindow, revealMessage, token, new());

    /// <summary>Runs a complete guard transaction through replaceable native boundaries.</summary>
    /// <param name="parentProcessId">The parent process identifier.</param>
    /// <param name="hostWindow">The verified host window.</param>
    /// <param name="revealMessage">The host reveal message.</param>
    /// <param name="token">The private handshake token.</param>
    /// <param name="operations">The native guard boundaries.</param>
    /// <returns>The guard exit status.</returns>
    public static int Run(int parentProcessId, nint hostWindow, uint revealMessage, string token, GuardOperations operations)
    {
        ArgumentNullException.ThrowIfNull(operations);
        if (!ValidRequest(parentProcessId, revealMessage, token))
        {
            return RecoveryConstants.InvalidUsage;
        }

        if (!operations.ValidateOwner(parentProcessId, hostWindow))
        {
            return RecoveryConstants.InvalidUsage;
        }

        var owner = operations.Owner(parentProcessId);
        const uint Access = RecoveryConstants.SynchronizeAccess | RecoveryConstants.QueryProcessAccess;
        using var parent = operations.OpenProcess(Access, false, (uint)parentProcessId);
        return parent.IsInvalid || owner is null || !operations.MatchesParent(parent, owner.Value)
            || !operations.RegisterHotKey(0, 1, operations.HotKeyModifiers, operations.HotKeyVirtualKey)
            ? 1
            : RunArmed(parent, owner.Value, hostWindow, revealMessage, token, operations);
    }

    /// <summary>Unwinds every acquired hotkey even when native discovery or handshake initialization fails.</summary>
    /// <param name="parent">The independently owned parent process handle.</param>
    /// <param name="owner">The verified host lifetime.</param>
    /// <param name="hostWindow">The host window.</param>
    /// <param name="revealMessage">The reveal notification.</param>
    /// <param name="token">The private handshake token.</param>
    /// <param name="operations">The native guard boundaries.</param>
    /// <returns>The guard completion status.</returns>
    internal static int RunArmed(SafeProcessHandle parent, RecoveryOwner owner, nint hostWindow, uint revealMessage, string token, GuardOperations operations)
    {
        GuardSnapshot? snapshot = null;
        EventWaitHandle? release = null;
        EventWaitHandle? completed = null;
        EventWaitHandle? incomplete = null;
        EventWaitHandle? request = null;
        var restored = false;
        var emergency = true;
        try
        {
            // The host can cancel and close its handles while taskbars are being enumerated.
            release = EventWaitHandle.OpenExisting($"Local\\VeyloraRx.Release.{token}");
            using var ready = EventWaitHandle.OpenExisting($"Local\\VeyloraRx.Ready.{token}");
            using var mapping = MemoryMappedFile.OpenExisting($"Local\\VeyloraRx.Snapshot.{token}");
            snapshot = new(mapping, owner);
            _ = snapshot.Counter(operations.Journal.CounterName);
            if (!PublishTaskbars(operations, snapshot))
            {
                return 1;
            }

            request = CreateListener(operations.Journal, out completed, out incomplete);
            if (request is null)
            {
                return 1;
            }

            if (!release.WaitOne(0))
            {
                if (!StillOwner(operations, parent, owner, hostWindow))
                {
                    return 1;
                }

                _ = ready.Set();
                emergency = Observe(parent, release, (owner.ProcessId, hostWindow, revealMessage), operations, request, snapshot.Windows);
            }
        }
        catch (Exception error) when (IsHandshakeFailure(error))
        {
            return 1;
        }
        finally
        {
            try
            {
                _ = release?.Set();
            }
            finally
            {
                release?.Dispose();
                using (snapshot)
                using (incomplete)
                using (completed)
                using (request)
                {
                    restored = RestoreAndAcknowledge(owner, snapshot, hostWindow, operations, emergency, (request, completed, incomplete));
                }
            }
        }

        return restored ? 0 : 1;
    }

    /// <summary>Restores a transaction through exact injected journal and native boundaries.</summary>
    /// <param name="owner">The exact host lifetime.</param>
    /// <param name="snapshot">The original fallback snapshot.</param>
    /// <param name="hostWindow">The host window.</param>
    /// <param name="operations">The guard boundaries.</param>
    /// <param name="emergency">Whether the host may be unable to return its own reservations.</param>
    /// <returns>Whether all recovery postconditions passed.</returns>
    internal static bool RestoreGuardTransaction(RecoveryOwner owner, GuardSnapshot? snapshot, nint hostWindow, GuardOperations operations, bool emergency = true)
    {
        if (!RestoreShell(owner, snapshot, hostWindow, operations))
        {
            return false;
        }

        var withdrawn = WaitForWithdrawal(hostWindow, owner.ProcessId, operations);
        if (!withdrawn)
        {
            PrioritizeTaskbars(snapshot, operations);
        }

        // A hidden surface can still own a reservation. Only an orderly release can skip cleanup.
        if (emergency || !withdrawn)
        {
            ReleaseReservations(snapshot, operations, hostWindow);
        }

        return withdrawn;
    }

    /// <summary>Revalidates an expired lease before releasing screen space on the guard worker.</summary>
    /// <param name="snapshot">Pre-mutation guard identities.</param>
    /// <param name="operations">Recovery boundaries.</param>
    /// <param name="hostWindow">Primary bar for this takeover.</param>
    internal static void ReleaseReservations(GuardSnapshot? snapshot, GuardOperations operations, nint hostWindow)
    {
        if (snapshot is { Generation: not 0 } && operations.Journal.PeerRetired(snapshot) && operations.ValidateOwner(snapshot.Owner.ProcessId, hostWindow))
        {
            operations.ReleaseAppBars(hostWindow, snapshot.Owner.ProcessId);
        }
    }

    /// <summary>Raises only the visible originals of a completed, still-current takeover.</summary>
    /// <param name="snapshot">Guard-owned pre-mutation identities.</param>
    /// <param name="operations">Session and placement operations.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void PrioritizeTaskbars(GuardSnapshot? snapshot, GuardOperations operations) =>
        PrioritizeTaskbars(snapshot, operations.Journal, operations.JournalPlatform, operations.RaiseTaskbar);

    /// <summary>Shares placement checks between the guard and the surviving host.</summary>
    /// <param name="snapshot">Original taskbar identities.</param>
    /// <param name="journal">Generation authority.</param>
    /// <param name="platform">Explorer identity reader.</param>
    /// <param name="raise">Nonactivating placement request.</param>
    internal static void PrioritizeTaskbars(GuardSnapshot? snapshot, RecoveryJournal journal, IRecoveryJournalPlatform platform, Action<nint> raise)
    {
        if (snapshot is not { Generation: not 0 })
        {
            return;
        }

        foreach (var window in snapshot.Windows)
        {
            if (window.Explorer.SessionId == platform.SessionId && platform.Matches(window) && journal.PeerRetired(snapshot))
            {
                raise((nint)window.Handle);
            }
        }
    }

    /// <summary>Monitors process loss, emergency input and sustained UI stalls independently.</summary>
    /// <param name="parent">Host process.</param>
    /// <param name="release">Normal release event.</param>
    /// <param name="window">Original shell window.</param>
    /// <param name="message">Reveal notification.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Observe(SafeProcessHandle parent, EventWaitHandle release, nint window, uint message)
    {
        using var request = new ManualResetEvent(false);
        _ = Observe(parent, release, (Environment.ProcessId, window, message), new(), request);
    }

    /// <summary>Observes parent loss and independently delivered emergency requests through native boundaries.</summary>
    /// <param name="parent">The exact parent process handle.</param>
    /// <param name="release">The revocation event.</param>
    /// <param name="host">The verified process, window and reveal notification.</param>
    /// <param name="operations">The private guard operations.</param>
    /// <param name="request">Independent repair signal from a second process.</param>
    /// <param name="windows">Original identities retained by the independent guard.</param>
    /// <returns>Whether recovery must tolerate an unavailable owner.</returns>
    /// <exception cref="Win32Exception">The native wait failed or reported an invalid signal.</exception>
    internal static bool Observe(
        SafeProcessHandle parent,
        EventWaitHandle release,
        (int ProcessId, nint Window, uint Message) host,
        GuardOperations operations,
        EventWaitHandle request,
        ReadOnlySpan<RecoveryWindowIdentity> windows = default)
    {
        var watchdog = new GuardWatchdog();
        var deadline = operations.Milliseconds() + RecoveryConstants.ProbeMilliseconds;
        while (true)
        {
            var remaining = (uint)Math.Max(0, deadline - operations.Milliseconds());
            var signal = operations.WaitForSignal(parent, release, request, remaining);
            if (signal < RecoveryConstants.GuardRequest)
            {
                return signal == 0;
            }

            ValidateSignal(signal);

            var emergency = signal == RecoveryConstants.GuardRequest || operations.EmergencyRequested();
            if (!emergency && operations.Milliseconds() < deadline)
            {
                continue;
            }

            if (!operations.ValidateOwner(host.ProcessId, host.Window))
            {
                return true;
            }

            var revoke = emergency || RecoveryPending(windows, operations, request);
            var result = Probe(host, operations, release, request, revoke);
            if (result == ProbeResult.Released)
            {
                return false;
            }

            if (watchdog.Observe(result == ProbeResult.Responsive, result == ProbeResult.Emergency))
            {
                // The UI can reenter its activation code before the posted Reveal runs.
                // Revoke the lease before owner revalidation or any notification attempt.
                _ = release.Set();
                NotifyHost(host, operations);
                return true;
            }

            deadline = operations.Milliseconds() + RecoveryConstants.ProbeMilliseconds;
        }
    }

    /// <summary>Drains the private guard queue without reading keyboard input from applications.</summary>
    /// <returns>Whether Windows delivered the recovery hotkey.</returns>
    internal static bool EmergencyRequested()
    {
        const int Batch = 32;
        const uint Quit = 0x0012;
        for (var count = 0; count < Batch; count++)
        {
            if (!NativeMethods.PeekMessage(out var message, 0, 0, 0, 1))
            {
                return false;
            }

            if (message.Id is RecoveryConstants.HotKeyMessage or Quit)
            {
                return true;
            }
        }

        // A pending hotkey must beat a due UI probe even behind a full batch of posts.
        // Windows also returns WM_QUIT regardless of this filter.
        return NativeMethods.PeekMessage(out _, 0, RecoveryConstants.HotKeyMessage, RecoveryConstants.HotKeyMessage, 1);
    }

    /// <summary>Verifies the parent executable before acquiring a recovery shortcut.</summary>
    /// <param name="processId">The exact parent process identifier.</param>
    /// <returns>The exact owner identity, or null for another executable.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static RecoveryOwner? ResolveOwner(int processId) => ResolveOwner(processId, OwnerLookup, OwnerModule);

    /// <summary>Resolves process lifetime only after the native module matches the current executable.</summary>
    /// <param name="processId">The expected process identifier.</param>
    /// <param name="lookup">The process lookup boundary.</param>
    /// <param name="module">The native executable-module reader.</param>
    /// <returns>The exact owner or null for an unverified executable.</returns>
    internal static RecoveryOwner? ResolveOwner(int processId, Func<int, Process> lookup, Func<Process, ProcessModule?> module)
    {
        try
        {
            using var process = lookup(processId);
            return !string.Equals(module(process)?.FileName, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase)
                ? null
                : new(processId, process.StartTime.ToUniversalTime().Ticks, process.SessionId);
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or Win32Exception)
        {
            // An exiting or inaccessible owner cannot authorize a guard.
            return null;
        }
    }

    /// <summary>Validates recovery protocol arguments without touching Windows.</summary>
    /// <param name="processId">The parent process identifier.</param>
    /// <param name="message">The host message identifier.</param>
    /// <param name="token">The synchronization token.</param>
    /// <returns>Whether the protocol arguments are valid.</returns>
    internal static bool ValidRequest(int processId, uint message, string token) =>
        Guid.TryParseExact(token, "N", out _) && processId > 0
        && message >= RecoveryConstants.FirstApplicationMessage && message <= RecoveryConstants.LastApplicationMessage;

    /// <summary>Validates the host window and interactive session before arming recovery.</summary>
    /// <param name="processId">The owner process.</param>
    /// <param name="window">The owner window.</param>
    /// <returns>Whether the current session owns the window.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool ValidateOwner(int processId, nint window) => ValidateOwner(processId, window, NativeMethods.ProcessIdToSessionId);

    /// <summary>Checks owner/session agreement through a replaceable Windows lookup.</summary>
    /// <param name="processId">The exact owner process.</param>
    /// <param name="window">The owner window.</param>
    /// <param name="lookup">The bounded session query.</param>
    /// <returns>Whether the owner belongs to this interactive session.</returns>
    internal static bool ValidateOwner(int processId, nint window, SessionLookup lookup)
    {
        _ = NativeMethods.GetWindowThreadProcessId(window, out uint windowProcessId);
        return windowProcessId == (uint)processId
            && lookup((uint)processId, out uint session)
            && lookup((uint)Environment.ProcessId, out uint ownSession)
            && session == ownSession;
    }

    /// <summary>Publishes a terminal outcome only for a fully acquired listener.</summary>
    /// <param name="owner">Verified host lifetime.</param>
    /// <param name="snapshot">Original taskbar identities.</param>
    /// <param name="hostWindow">Primary desktop bar.</param>
    /// <param name="operations">Recovery boundaries.</param>
    /// <param name="emergency">Whether host cleanup may have been interrupted.</param>
    /// <param name="signals">Guard-owned request and outcome events.</param>
    /// <returns>Whether the guard verified recovery.</returns>
    private static bool RestoreAndAcknowledge(
        RecoveryOwner owner,
        GuardSnapshot? snapshot,
        nint hostWindow,
        GuardOperations operations,
        bool emergency,
        (EventWaitHandle? Request, EventWaitHandle? Completed, EventWaitHandle? Incomplete) signals)
    {
        var restored = false;
        try
        {
            restored = RestoreGuardTransaction(owner, snapshot, hostWindow, operations, emergency);
            return restored;
        }
        finally
        {
            if (signals.Request is not null)
            {
                _ = (restored ? signals.Completed! : signals.Incomplete!).Set();
            }
        }
    }

    /// <summary>Revalidates both the host window and process lifetime immediately before readiness.</summary>
    /// <param name="operations">Guard boundaries.</param>
    /// <param name="parent">Original process handle.</param>
    /// <param name="owner">Expected host lifetime.</param>
    /// <param name="hostWindow">Window supplied by the host.</param>
    /// <returns>Whether both identities still match.</returns>
    private static bool StillOwner(GuardOperations operations, SafeProcessHandle parent, RecoveryOwner owner, nint hostWindow) =>
        operations.ValidateOwner(owner.ProcessId, hostWindow) && operations.MatchesParent(parent, owner);

    /// <summary>Publishes the request last. The caller disposes all acquired signals, even on partial failure.</summary>
    /// <param name="journal">Names shared with independent repair clients.</param>
    /// <param name="completed">Successful recovery signal.</param>
    /// <param name="incomplete">Unconfirmed recovery signal.</param>
    /// <returns>The request event only when every signal belongs to this guard.</returns>
    private static EventWaitHandle? CreateListener(RecoveryJournal journal, out EventWaitHandle? completed, out EventWaitHandle? incomplete)
    {
        completed = CreateSignal(journal.CompletionName);
        incomplete = completed is null ? null : CreateSignal(journal.IncompleteName);
        return incomplete is null ? null : CreateSignal(journal.RequestName);
    }

    /// <summary>Creates a fresh manual-reset event without changing an older listener.</summary>
    /// <param name="name">Session-local repair event name.</param>
    /// <returns>The new event, or null if another handle still holds the name.</returns>
    private static EventWaitHandle? CreateSignal(string name)
    {
        var signal = new EventWaitHandle(false, EventResetMode.ManualReset, name, out var created);
        if (created)
        {
            return signal;
        }

        signal.Dispose();
        return null;
    }

    /// <summary>Bounds asynchronous window withdrawal after native taskbar recovery.</summary>
    /// <param name="host">The original bar.</param>
    /// <param name="process">Verified owner.</param>
    /// <param name="operations">Guard boundaries.</param>
    /// <returns>Whether the shell surfaces no longer obscure Windows.</returns>
    private static bool WaitForWithdrawal(nint host, int process, GuardOperations operations)
    {
        for (var attempt = 0; attempt < RecoveryConstants.VisibilityAttempts; attempt++)
        {
            if (operations.HostWithdrawn(host, process))
            {
                return true;
            }

            operations.Native.Delay(RecoveryConstants.PollMilliseconds);
        }

        return operations.HostWithdrawn(host, process);
    }

    /// <summary>Completes journal and Explorer repair independently of the UI thread.</summary>
    /// <param name="owner">The exact host lifetime.</param>
    /// <param name="snapshot">Fallback visibility snapshot.</param>
    /// <param name="hostWindow">Primary bar.</param>
    /// <param name="operations">Guard boundaries.</param>
    /// <returns>Whether Explorer and journal recovery completed.</returns>
    private static bool RestoreShell(RecoveryOwner owner, GuardSnapshot? snapshot, nint hostWindow, GuardOperations operations)
    {
        var pending = snapshot is { Pending: true } ? snapshot : null;
        RecoveryWindowIdentity[]? retired = null;
        bool restored;
        bool available;
        try
        {
            restored = operations.Journal.ReplayWithFallback(operations.JournalPlatform, owner, snapshot, operations.Native, (_, windows) => retired = windows);
        }
        finally
        {
            try
            {
                operations.HideHost(hostWindow, owner.ProcessId);
            }
            finally
            {
                try
                {
                    _ = operations.UnregisterHotKey(0, 1);
                }
                finally
                {
                    available = WindowsRecoveryPlatform.EnsureExplorerAvailable(operations.Native, retired is not null || snapshot?.IncludesPrimary == true);
                }
            }
        }

        if (available && (retired is null ? restored : operations.Journal.CompleteGuardReplay(operations.JournalPlatform, operations.Native, owner, retired, snapshot)))
        {
            return true;
        }

        // Release revokes permission to hide. It does not prove the host finished restoring.
        return snapshot is { Pending: true }
            ? operations.Journal.RetryWithoutHost(operations.JournalPlatform, snapshot, operations.Native)
            : available && operations.Journal.PeerRetired(pending);
    }

    /// <summary>Captures taskbars only after the guard owns its handshake handles.</summary>
    /// <param name="operations">The taskbar discovery boundaries.</param>
    /// <param name="snapshot">The guard's open view of the handshake.</param>
    /// <returns>Whether the original taskbar identities fit and were published.</returns>
    private static bool PublishTaskbars(GuardOperations operations, GuardSnapshot snapshot)
    {
        var taskbars = operations.Taskbars();
        return taskbars.Length <= RecoveryConstants.MaximumTaskbars && snapshot.Publish(operations.Native.CaptureSnapshot(taskbars));
    }

    /// <summary>Classifies expected native and shared-object failures during guard setup and observation.</summary>
    /// <param name="error">The failure reported by Windows.</param>
    /// <returns>Whether the guard should report a failed handshake after restoring the desktop.</returns>
    private static bool IsHandshakeFailure(Exception error) =>
        error is IOException or UnauthorizedAccessException or WaitHandleCannotBeOpenedException or Win32Exception;

    /// <summary>Divides a stalled health check into bounded sends without counting retries as separate failures.</summary>
    /// <param name="host">Owner identity and window.</param>
    /// <param name="operations">Native guard operations.</param>
    /// <param name="release">Normal guard shutdown signal.</param>
    /// <param name="request">Independent repair event.</param>
    /// <param name="revoke">Whether urgent recovery already superseded the probe.</param>
    /// <returns>The outcome for the watchdog.</returns>
    private static ProbeResult Probe(
        (int ProcessId, nint Window, uint Message) host,
        GuardOperations operations,
        EventWaitHandle release,
        EventWaitHandle request,
        bool revoke)
    {
        if (revoke)
        {
            return ProbeResult.Emergency;
        }

        const int Attempts = RecoveryConstants.ProbeBudgetMilliseconds / RecoveryConstants.ProbeSliceMilliseconds;
        var start = operations.Milliseconds();
        for (var attempt = 0; attempt < Attempts; attempt++)
        {
            if (operations.Responds(host.Window))
            {
                return ProbeResult.Responsive;
            }

            if (release.WaitOne(0))
            {
                return ProbeResult.Released;
            }

            var elapsed = operations.Milliseconds() - start;
            if (elapsed <= 0)
            {
                return ProbeResult.Stalled;
            }

            if (request.WaitOne(0) || operations.EmergencyRequested() || !operations.ValidateOwner(host.ProcessId, host.Window))
            {
                return ProbeResult.Emergency;
            }

            if (elapsed >= RecoveryConstants.ProbeBudgetMilliseconds)
            {
                break;
            }
        }

        return ProbeResult.Stalled;
    }

    /// <summary>Checks urgent signals before each taskbar lookup and the synchronous UI probe.</summary>
    /// <param name="windows">Captured taskbar identities.</param>
    /// <param name="operations">Native guard operations.</param>
    /// <param name="request">Independent repair event.</param>
    /// <returns>Whether to skip probing and restore immediately.</returns>
    private static bool RecoveryPending(ReadOnlySpan<RecoveryWindowIdentity> windows, GuardOperations operations, EventWaitHandle request)
    {
        foreach (var window in windows)
        {
            if (request.WaitOne(0) || operations.EmergencyRequested() || !operations.JournalPlatform.Matches(window))
            {
                return true;
            }
        }

        return request.WaitOne(0) || operations.EmergencyRequested();
    }

    /// <summary>Checks for a recycled handle after the potentially blocking UI probe.</summary>
    /// <param name="host">The original owner, window and reveal message.</param>
    /// <param name="operations">Guard boundaries.</param>
    private static void NotifyHost((int ProcessId, nint Window, uint Message) host, GuardOperations operations)
    {
        if (operations.ValidateOwner(host.ProcessId, host.Window))
        {
            // A queued message does not prove that the UI can process it.
            _ = operations.PostMessage(host.Window, host.Message, 0, 0);
        }
    }

    /// <summary>Rejects invalid wait results before interpreting any input.</summary>
    /// <param name="signal">The native wait result.</param>
    /// <exception cref="Win32Exception">The native wait failed or reported an invalid signal.</exception>
    private static void ValidateSignal(uint signal)
    {
        if (signal > RecoveryConstants.GuardHandles && signal != RecoveryConstants.WaitTimeout)
        {
            throw new Win32Exception();
        }
    }
}
