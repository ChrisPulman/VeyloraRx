// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace VeyloraRx.Events;

/// <summary>Posts a coalesced notification when another process changes a window.</summary>
/// <remarks>Construct and dispose on the same thread, which must run a Windows message loop.</remarks>
[DebuggerDisplay("Listening = {IsListening}")]
public sealed partial class WindowEvents : IDisposable
{
    /// <summary>The foreground change event.</summary>
    private const uint Foreground = 3;

    /// <summary>The destination window.</summary>
    private readonly nint _hostWindow;

    /// <summary>The destination message.</summary>
    private readonly uint _message;

    /// <summary>The native operations.</summary>
    private readonly IWindowEventNative _native;

    /// <summary>The rooted native callback.</summary>
    private readonly WinEventCallback _callback;

    /// <summary>The registered hooks.</summary>
    private readonly nint[] _hooks = new nint[3];

    /// <summary>Whether a notification is pending.</summary>
    private int _pending;

    /// <summary>Whether listening has stopped.</summary>
    private int _disposed;

    /// <summary>Initializes a new instance of the <see cref="WindowEvents"/> class.</summary>
    /// <param name="hostWindow">Window receiving notifications.</param>
    /// <param name="message">Application-defined message to post.</param>
    public WindowEvents(nint hostWindow, uint message)
        : this(hostWindow, message, NativeMethods.Instance)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="WindowEvents"/> class with native operations.</summary>
    /// <param name="hostWindow">The destination window.</param>
    /// <param name="message">The notification message.</param>
    /// <param name="native">The native operations.</param>
    internal WindowEvents(nint hostWindow, uint message, IWindowEventNative native)
    {
        ArgumentOutOfRangeException.ThrowIfZero(hostWindow);
        _hostWindow = hostWindow;
        _message = message;
        _native = native;
        _callback = OnEvent;
        _hooks[0] = native.Hook(Foreground, Foreground, _callback);
        _hooks[1] = native.Hook(0x16, 0x17, _callback);
        _hooks[2] = native.Hook(0x8000, 0x800C, _callback);
        if (Array.Exists(_hooks, static hook => hook == 0))
        {
            Dispose();
        }
    }

    /// <summary>Gets whether all event hooks were installed successfully.</summary>
    public bool IsListening => Volatile.Read(ref _disposed) == 0;

    /// <summary>Gets the UI-thread observer for window creation and destruction before refresh coalescing.</summary>
    public Action<nint>? LifetimeChanged { get; init; }

    /// <summary>Allows the next event to post a notification. Call before refreshing the window list.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Acknowledge() => Interlocked.Exchange(ref _pending, 0);

    /// <summary>Removes all installed hooks.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        foreach (var hook in _hooks)
        {
            if (hook != 0)
            {
                _native.Unhook(hook);
            }
        }

        GC.KeepAlive(_callback);
    }

    /// <summary>Determines whether an event affects the window list.</summary>
    /// <param name="eventType">The event type.</param>
    /// <returns>Whether the event is relevant.</returns>
    private static bool IsRelevant(uint eventType) => eventType is Foreground or 0x16 or 0x17 or 0x8000 or 0x8001 or 0x8002 or 0x8003 or 0x800C;

    /// <summary>Filters native notifications and queues at most one refresh.</summary>
    /// <param name="hook">The hook.</param>
    /// <param name="eventType">The event type.</param>
    /// <param name="window">The affected window.</param>
    /// <param name="objectId">The object identifier.</param>
    /// <param name="childId">The child identifier.</param>
    /// <param name="thread">The event thread.</param>
    /// <param name="time">The event time.</param>
    private void OnEvent(nint hook, uint eventType, nint window, int objectId, int childId, uint thread, uint time)
    {
        if (Volatile.Read(ref _disposed) != 0 || window == 0 || objectId != 0 || childId != 0
            || !IsRelevant(eventType))
        {
            return;
        }

        if (eventType is 0x8000 or 0x8001)
        {
            LifetimeChanged?.Invoke(window);
        }

        RequestRefresh();
    }

    /// <summary>Coalesces refresh requests while permitting retry after a failed post.</summary>
    private void RequestRefresh()
    {
        if (Interlocked.CompareExchange(ref _pending, 1, 0) == 0 && !_native.Post(_hostWindow, _message))
        {
            _ = Interlocked.Exchange(ref _pending, 0);
        }
    }

    /// <summary>Windows event hook and message operations.</summary>
    internal sealed partial class NativeMethods : IWindowEventNative
    {
        /// <summary>Do not deliver events from this process.</summary>
        private const uint SkipOwnProcess = 2;

        /// <summary>Gets the shared native implementation.</summary>
        internal static NativeMethods Instance { get; } = new();

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public nint Hook(uint minimum, uint maximum, WinEventCallback callback) =>
            SetWinEventHook(minimum, maximum, 0, Marshal.GetFunctionPointerForDelegate(callback), 0, 0, SkipOwnProcess);

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Unhook(nint hook) => _ = UnhookWinEvent(hook);

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool Post(nint window, uint message) => PostMessage(window, message, 0, 0);

        /// <summary>Registers a Windows event hook.</summary>
        /// <param name="eventMin">The first event.</param>
        /// <param name="eventMax">The last event.</param>
        /// <param name="module">The callback module.</param>
        /// <param name="callback">The callback pointer.</param>
        /// <param name="process">The process filter.</param>
        /// <param name="thread">The thread filter.</param>
        /// <param name="flags">The hook flags.</param>
        /// <returns>The hook handle.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("user32.dll")]
        private static partial nint SetWinEventHook(uint eventMin, uint eventMax, nint module, nint callback, uint process, uint thread, uint flags);

        /// <summary>Removes a Windows event hook.</summary>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool UnhookWinEvent(nint hook);

        /// <summary>Posts a Windows message.</summary>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("user32.dll", EntryPoint = "PostMessageW")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool PostMessage(nint window, uint message, nuint wParam, nint lParam);
    }
}
