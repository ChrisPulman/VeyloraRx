// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace VeyloraRx.Clipboard;

/// <summary>Owns current-session notifications for a host window. Use on its message thread.</summary>
[DebuggerDisplay("Registered={IsRegistered}")]
public sealed class ClipboardSessionNotifications : IDisposable
{
    /// <summary>The unlock notification reason.</summary>
    private const nuint SessionUnlock = 8;

    /// <summary>The protected history.</summary>
    private readonly ClipboardHistory _history;

    /// <summary>The registered session query adapter.</summary>
    private readonly ISessionNotificationNative _native;

    /// <summary>The owned registration.</summary>
    private readonly SessionNotificationHandle _registration;

    /// <summary>Initializes a new instance of the <see cref="ClipboardSessionNotifications"/> class.</summary>
    /// <param name="window">An owned host window receiving WM_WTSSESSION_CHANGE.</param>
    /// <param name="history">The history to redact and gate.</param>
    public ClipboardSessionNotifications(nint window, ClipboardHistory history)
        : this(window, history, new WindowsSessionNotificationNative())
    {
    }

    /// <summary>Initializes a new instance of the <see cref="ClipboardSessionNotifications"/> class.</summary>
    /// <param name="window">The host window.</param>
    /// <param name="history">The protected history.</param>
    /// <param name="native">The registration operations.</param>
    internal ClipboardSessionNotifications(nint window, ClipboardHistory history, ISessionNotificationNative native)
    {
        ArgumentNullException.ThrowIfNull(history);
        _history = history;
        _native = native;
        _registration = new(window, native);
        HandleSessionChange(SessionUnlock);
    }

    /// <summary>Gets a value indicating whether the current registration is active.</summary>
    public bool IsRegistered => !_registration.IsInvalid && !_registration.IsClosed;

    /// <summary>Redacts history for each WM_WTSSESSION_CHANGE; only unlock enables retention again.</summary>
    /// <param name="reason">The message's wParam session-change reason.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void HandleSessionChange(nuint reason)
    {
        _history.SetSessionMonitoring(false);
        if (IsRegistered && reason == SessionUnlock)
        {
            _history.ConfirmUnlock(_native);
        }
    }

    /// <summary>Disables retention, clears history, and unregisters exactly once before destroying the host window.</summary>
    public void Dispose()
    {
        _history.SetSessionMonitoring(false);
        _registration.Dispose();
    }
}
