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

        using var parent = operations.OpenProcess(RecoveryConstants.SynchronizeAccess, false, (uint)parentProcessId);
        var owner = operations.Owner(parentProcessId);
        return parent.IsInvalid || owner is null || !operations.RegisterHotKey(0, 1, operations.HotKeyModifiers, operations.HotKeyVirtualKey)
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
        var restored = false;
        try
        {
            var taskbars = operations.Taskbars();
            release = EventWaitHandle.OpenExisting($"Local\\VeyloraRx.Release.{token}");
            using var ready = EventWaitHandle.OpenExisting($"Local\\VeyloraRx.Ready.{token}");
            using var mapping = MemoryMappedFile.OpenExisting($"Local\\VeyloraRx.Snapshot.{token}");
            snapshot = new(mapping, owner);
            if (taskbars.Length > RecoveryConstants.MaximumTaskbars || !snapshot.Publish(operations.Native.CaptureSnapshot(taskbars)))
            {
                return 1;
            }

            completed = new(false, EventResetMode.ManualReset, operations.Journal.CompletionName);
            using var request = new EventWaitHandle(false, EventResetMode.ManualReset, operations.Journal.RequestName);
            _ = ready.Set();
            Observe(parent, release, hostWindow, revealMessage, operations, request);
        }
        catch (IOException)
        {
            return 1;
        }
        catch (UnauthorizedAccessException)
        {
            return 1;
        }
        catch (WaitHandleCannotBeOpenedException)
        {
            return 1;
        }
        catch (Win32Exception)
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
                using (completed)
                {
                    restored = RestoreGuardTransaction(owner, snapshot, hostWindow, operations);
                    if (restored)
                    {
                        _ = completed?.Set();
                    }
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
    /// <returns>Whether all recovery postconditions passed.</returns>
    internal static bool RestoreGuardTransaction(RecoveryOwner owner, GuardSnapshot? snapshot, nint hostWindow, GuardOperations operations)
    {
        var restored = false;
        var taskbars = snapshot?.Windows ?? [];
        try
        {
            var outcome = operations.Journal.Restore(operations.JournalPlatform, owner, snapshot);
            if (outcome == ReplayResult.Pending)
            {
                operations.Native.Delay(RecoveryConstants.PollMilliseconds);
                outcome = operations.Journal.Restore(operations.JournalPlatform, owner, snapshot);
            }

            if (outcome == ReplayResult.Pending)
            {
                operations.Native.RestoreSnapshot(operations.JournalPlatform, taskbars);
            }

            restored = outcome == ReplayResult.Complete;
        }
        catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            operations.Native.RestoreSnapshot(operations.JournalPlatform, taskbars);
        }
        finally
        {
            operations.HideHost(hostWindow, owner.ProcessId);
            _ = operations.UnregisterHotKey(0, 1);
        }

        return WindowsRecoveryPlatform.EnsureExplorerAvailable(operations.Native) && restored;
    }

    /// <summary>Monitors process loss, emergency input and sustained UI stalls independently.</summary>
    /// <param name="parent">Host process.</param>
    /// <param name="release">Normal release event.</param>
    /// <param name="window">Original shell window.</param>
    /// <param name="message">Reveal notification.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Observe(SafeProcessHandle parent, EventWaitHandle release, nint window, uint message) => Observe(parent, release, window, message, new());

    /// <summary>Observes parent loss and independently delivered emergency requests through native boundaries.</summary>
    /// <param name="parent">The exact parent process handle.</param>
    /// <param name="release">The revocation event.</param>
    /// <param name="window">The host window.</param>
    /// <param name="message">The reveal notification.</param>
    /// <param name="operations">The private guard operations.</param>
    /// <param name="request">Optional independent repair signal from a second process.</param>
    internal static void Observe(SafeProcessHandle parent, EventWaitHandle release, nint window, uint message, GuardOperations operations, EventWaitHandle? request = null)
    {
        const uint Poll = 150;
        var watchdog = new GuardWatchdog();
        while (operations.WaitForProcess(parent, Poll) == RecoveryConstants.WaitTimeout && !release.WaitOne(0))
        {
            var emergency = operations.EmergencyRequested() || request?.WaitOne(0) == true;
            var responsive = emergency || !watchdog.ProbeDue || operations.Responds(window);
            if (!watchdog.Observe(responsive, emergency))
            {
                continue;
            }

            _ = operations.PostMessage(window, message, 0, 0);
            return;
        }
    }

    /// <summary>Drains the private guard queue without reading keyboard input from applications.</summary>
    /// <returns>Whether Windows delivered the recovery hotkey.</returns>
    internal static bool EmergencyRequested()
    {
        while (NativeMethods.PeekMessage(out NativeMethods.Message message, 0, 0, 0, 1))
        {
            if (message.Id == RecoveryConstants.HotKeyMessage)
            {
                return true;
            }
        }

        return false;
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
}
