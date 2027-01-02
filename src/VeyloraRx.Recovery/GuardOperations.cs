// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using Microsoft.Win32.SafeHandles;

namespace VeyloraRx.Recovery;

/// <summary>Replaceable guard boundaries; production defaults reserve the recovery chord only after owner validation.</summary>
[System.Diagnostics.DebuggerDisplay("Guard native boundaries")]
public sealed class GuardOperations
{
    /// <summary>Gets the exact host-window/session validator.</summary>
    public Func<int, nint, bool> ValidateOwner { get; init; } = RecoveryGuard.ValidateOwner;

    /// <summary>Gets the independently held parent process handle.</summary>
    public Func<uint, bool, uint, SafeProcessHandle> OpenProcess { get; init; } = NativeMethods.OpenProcess;

    /// <summary>Gets the verified same-executable owner identity resolver.</summary>
    public Func<int, RecoveryOwner?> Owner { get; init; } = RecoveryGuard.ResolveOwner;

    /// <summary>Gets the hotkey registration primitive.</summary>
    public Func<nint, int, uint, uint, bool> RegisterHotKey { get; init; } = NativeMethods.RegisterHotKey;

    /// <summary>Gets the hotkey release primitive.</summary>
    public Func<nint, int, bool> UnregisterHotKey { get; init; } = NativeMethods.UnregisterHotKey;

    /// <summary>Gets the exact parent-process window withdrawal operation.</summary>
    public Action<nint, int> HideHost { get; init; } = NativeMethods.WithdrawHost;

    /// <summary>Gets the independent check that the original shell surfaces have withdrawn.</summary>
    public Func<nint, int, bool> HostWithdrawn { get; init; } = NativeMethods.HostWithdrawn;

    /// <summary>Gets the hotkey modifiers; tests may substitute a private-desktop chord.</summary>
    public uint HotKeyModifiers { get; init; } = RecoveryConstants.EmergencyModifiers;

    /// <summary>Gets the hotkey virtual key; production uses F11.</summary>
    public uint HotKeyVirtualKey { get; init; } = RecoveryConstants.F11Key;

    /// <summary>Gets the visible native taskbar snapshot.</summary>
    public Func<nint[]> Taskbars { get; init; } = static () => NativeMethods.FindTaskbars();

    /// <summary>Gets the combined process, revocation, independent request and private message wait.</summary>
    public Func<SafeProcessHandle, EventWaitHandle, EventWaitHandle, uint, uint> WaitForSignal { get; init; } = NativeMethods.WaitForSignal;

    /// <summary>Gets the monotonic clock for UI health deadlines.</summary>
    public Func<long> Milliseconds { get; init; } = static () => Environment.TickCount64;

    /// <summary>Gets the bounded host responsiveness probe.</summary>
    public Func<nint, bool> Responds { get; init; } = NativeMethods.Responds;

    /// <summary>Gets the guard's private message-queue hotkey reader.</summary>
    public Func<bool> EmergencyRequested { get; init; } = RecoveryGuard.EmergencyRequested;

    /// <summary>Gets the asynchronous reveal notification primitive.</summary>
    public Func<nint, uint, nuint, nint, bool> PostMessage { get; init; } = NativeMethods.PostMessage;

    /// <summary>Gets the durable transaction journal.</summary>
    public RecoveryJournal Journal { get; init; } = new(WindowsRecoveryJournalPlatform.JournalPath);

    /// <summary>Gets the exact taskbar lifetime and visibility adapter.</summary>
    public IRecoveryJournalPlatform JournalPlatform { get; init; } = new WindowsRecoveryJournalPlatform();

    /// <summary>Gets native availability and fallback operations.</summary>
    public RecoveryNativeOperations Native { get; init; } = RecoveryNativeOperations.Default;

    /// <summary>Gets the nonactivating placement request for a restored taskbar.</summary>
    internal Action<nint> RaiseTaskbar { get; init; } = NativeMethods.RaiseVisible;

    /// <summary>Gets the bounded fallback for a frozen owner's screen reservations.</summary>
    internal Action<nint, int> ReleaseAppBars { get; init; } = NativeMethods.ReleaseAppBars;

    /// <summary>Gets the lifetime check for the retained process handle.</summary>
    internal Func<SafeProcessHandle, RecoveryOwner, bool> MatchesParent { get; init; } = NativeMethods.MatchesParent;
}
