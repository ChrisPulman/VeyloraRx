// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Diagnostics;

namespace VeyloraRx.Recovery;

/// <summary>Small replaceable native boundaries for real ownership orchestration and isolated tests.</summary>
[DebuggerDisplay("Recovery native operations")]
public sealed class RecoveryNativeOperations
{
    /// <summary>Optional confirmation hook for an acknowledged startup.</summary>
    private readonly Func<EventWaitHandle, bool>? _confirmReady;

    /// <summary>Gets the shared production adapters.</summary>
    public static RecoveryNativeOperations Default { get; } = new();

    /// <summary>Gets the current shell window without mutating it.</summary>
    public Func<nint> ShellWindow { get; init; } = NativeMethods.GetShellWindow;

    /// <summary>Gets the read-only check for a visible primary taskbar owned by the current shell.</summary>
    public Func<bool> PrimaryVisible { get; init; } = NativeMethods.HasVisiblePrimary;

    /// <summary>Gets the read-only same-session Explorer process test.</summary>
    public Func<bool> ExplorerRunning { get; init; } = WindowsRecoveryPlatform.ExplorerExistsInSession;

    /// <summary>Gets the operating-system process launcher.</summary>
    public Func<ProcessStartInfo, Process?> StartProcess { get; init; } = Process.Start;

    /// <summary>Gets the bounded wait operation.</summary>
    public Action<int> Delay { get; init; } = Thread.Sleep;

    /// <summary>Gets the current exact host process lifetime.</summary>
    public Func<RecoveryOwner> Owner { get; init; } = static () => WindowsRecoveryJournalPlatform.CurrentOwner;

    /// <summary>Gets the exact visible taskbar identity reader.</summary>
    public Func<nint, RecoveryWindowIdentity> Capture { get; init; } = WindowsRecoveryJournalPlatform.Capture;

    /// <summary>Gets the exact host-window withdrawal operation.</summary>
    public Action<nint> HideHost { get; init; } = static window => NativeMethods.WithdrawHost(window, Environment.ProcessId);

    /// <summary>Gets the in-memory fallback restoration operation.</summary>
    public Func<nint[], bool> RestoreTaskbars { get; init; } = NativeMethods.RestoreTaskbars;

    /// <summary>Gets the guard process lifetime test.</summary>
    public Func<Process, bool> ProcessAlive { get; init; } = static process => !process.HasExited;

    /// <summary>Gets the previous guard's bounded shutdown wait.</summary>
    public Func<Process, int, bool> WaitForExit { get; init; } = static (process, timeout) => process.WaitForExit(timeout);

    /// <summary>Gets the guard readiness acknowledgement wait.</summary>
    public Func<EventWaitHandle, bool> WaitForReady
    {
        get => _confirmReady ?? (static ready => ready.WaitOne(TimeSpan.FromSeconds(RecoveryConstants.ReadyTimeoutSeconds)));
        init => _confirmReady = value;
    }

    /// <summary>Gets the nonblocking check for remaining desktop surfaces.</summary>
    internal Func<nint, int, bool> HostWithdrawn { get; init; } = NativeMethods.HostWithdrawn;

    /// <summary>Gets the asynchronous placement request for a restored taskbar.</summary>
    internal Action<nint> RaiseTaskbar { get; init; } = NativeMethods.RaiseVisible;

    /// <summary>Gets synchronous reservation cleanup for the surviving host worker.</summary>
    internal Action<nint, int> RemoveReservations { get; init; } = NativeMethods.RemoveReservations;

    /// <summary>Gets the host signal that asks the independent guard to release ownership.</summary>
    internal Action<EventWaitHandle> ReleaseGuard { get; init; } = static release => _ = release.Set();

    /// <summary>Gets a caller-owned handle for an independent guard signal, if present.</summary>
    internal Func<string, EventWaitHandle?> OpenEvent { get; init; } = static name =>
        EventWaitHandle.TryOpenExisting(name, out var handle) ? handle : null;

    /// <summary>Waits once for readiness or revocation and honors an injected confirmation only after readiness.</summary>
    /// <param name="guard">Exact child process returned by startup.</param>
    /// <param name="release">Guard withdrawal event.</param>
    /// <param name="ready">Guard acknowledgement.</param>
    /// <param name="revealRequest">Independent manual-reset request.</param>
    /// <returns>Whether the child acknowledged before cancellation.</returns>
    internal bool AwaitGuard(Process guard, EventWaitHandle release, EventWaitHandle ready, WaitHandle? revealRequest)
    {
        const uint TimeoutMilliseconds = RecoveryConstants.ReadyTimeoutSeconds * (uint)TimeSpan.MillisecondsPerSecond;
        return NativeMethods.WaitForGuardReady(guard.SafeHandle, release, ready, revealRequest, TimeoutMilliseconds)
            && _confirmReady?.Invoke(ready) != false;
    }

    /// <summary>Checks for a usable Windows desktop without waiting or launching processes.</summary>
    /// <returns>Whether both the shell and verified primary taskbar are available.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal bool PrimaryReady() => ShellReady(ShellWindow(), true);

    /// <summary>Rejects a primary taskbar observation that spans a shell restart.</summary>
    /// <param name="shell">Desktop window observed before taskbar discovery.</param>
    /// <param name="requirePrimary">Whether the recorded desktop included a primary taskbar.</param>
    /// <returns>Whether the required surfaces were observed together.</returns>
    internal bool ShellReady(nint shell, bool requirePrimary) =>
        shell != 0 && (!requirePrimary || (PrimaryVisible() && ShellWindow() == shell));

    /// <summary>Captures process lifetimes before takeover can mutate the discovered surfaces.</summary>
    /// <param name="handles">Originally visible Explorer taskbars.</param>
    /// <returns>The identities, or an empty snapshot if discovery raced with window destruction.</returns>
    internal RecoveryWindowIdentity[] CaptureSnapshot(nint[] handles)
    {
        var result = new RecoveryWindowIdentity[handles.Length];
        try
        {
            for (var index = 0; index < handles.Length; index++)
            {
                result[index] = Capture(handles[index]);
            }

            return result;
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            Trace.TraceWarning("Taskbar identity unavailable ({0})", error.HResult);
            return [];
        }
    }

    /// <summary>Restricts emergency recovery to the exact surfaces captured before the guard signalled readiness.</summary>
    /// <param name="platform">Identity verification boundary.</param>
    /// <param name="snapshot">Originally visible taskbars.</param>
    internal void RestoreSnapshot(IRecoveryJournalPlatform platform, RecoveryWindowIdentity[] snapshot)
    {
        if (platform is ITaskbarReplay { Batch: not null })
        {
            try
            {
                var session = platform.SessionId;
                foreach (var item in snapshot)
                {
                    if (item.Explorer.SessionId != session)
                    {
                        return;
                    }
                }

                _ = RecoveryJournal.RestoreSurfaces(platform, snapshot, out _);
            }
            catch (System.ComponentModel.Win32Exception error)
            {
                Trace.TraceWarning("Snapshot restoration failed ({0})", error.NativeErrorCode);
            }

            return;
        }

        var single = new nint[1];
        foreach (var window in snapshot)
        {
            try
            {
                if (window.Explorer.SessionId != platform.SessionId || !platform.Matches(window))
                {
                    continue;
                }

                single[0] = (nint)window.Handle;
                _ = RestoreTaskbars(single);
            }
            catch (System.ComponentModel.Win32Exception error)
            {
                Trace.TraceWarning("Taskbar restoration failed ({0})", error.NativeErrorCode);
            }
        }
    }
}
