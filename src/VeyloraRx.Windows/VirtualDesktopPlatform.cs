// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Windows;

/// <summary>Applies supported desktop policy over a testable native boundary.</summary>
[System.Diagnostics.DebuggerDisplay("Desktop manager initialized = {_initialized}")]
internal sealed class VirtualDesktopPlatform : IVirtualDesktopPlatform
{
    /// <summary>Defines the Windows key.</summary>
    private const ushort WindowsKey = 0x5B;

    /// <summary>Defines the right Windows key.</summary>
    private const ushort RightWindowsKey = 0x5C;

    /// <summary>Defines the Control key.</summary>
    private const ushort ControlKey = 0x11;

    /// <summary>Defines the Shift key.</summary>
    private const ushort ShiftKey = 0x10;

    /// <summary>Defines the Alt key.</summary>
    private const ushort AltKey = 0x12;

    /// <summary>Defines the Tab key.</summary>
    private const ushort TabKey = 0x09;

    /// <summary>Defines the Right arrow key.</summary>
    private const ushort RightKey = 0x27;

    /// <summary>Defines the Left arrow key.</summary>
    private const ushort LeftKey = 0x25;

    /// <summary>Defines the D key.</summary>
    private const ushort CreateKey = 0x44;

    /// <summary>Defines the physical key-down mask.</summary>
    private const int KeyDownMask = 0x8000;

    /// <summary>Defines the maximum shortcut input count.</summary>
    private const int MaximumInputs = 6;

    /// <summary>Stores the native calls.</summary>
    private readonly IDesktopNativeApi _api;

    /// <summary>Tracks a balanced COM initialization.</summary>
    private readonly bool _initialized;

    /// <summary>Tracks completed disposal.</summary>
    private int _disposed;

    /// <summary>Initializes a new instance of the <see cref="VirtualDesktopPlatform"/> class.</summary>
    /// <param name="api">The native calls.</param>
    internal VirtualDesktopPlatform(IDesktopNativeApi api)
    {
        _api = api;
        _initialized = api.InitializeApartment() >= 0;
    }

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public bool IsCurrent(nint window) => QueryCurrent(window, true);

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public bool IsKnownCurrent(nint window) => QueryCurrent(window, false);

    /// <inheritdoc />
    public bool Follow(nint shellWindow, nint foreground)
    {
        if (Volatile.Read(ref _disposed) != 0 || !_initialized || !CanFollow(shellWindow, foreground) || _api.CreateManager(out var manager) < 0 || manager == 0)
        {
            return false;
        }

        try
        {
            if (_api.IsCurrent(manager, shellWindow, out var current) < 0)
            {
                return false;
            }

            if (current != 0)
            {
                return true;
            }

            return _api.GetDesktop(manager, foreground, out var desktop) >= 0 && desktop != Guid.Empty && _api.Move(manager, shellWindow, in desktop) >= 0;
        }
        finally
        {
            _api.Release(manager);
        }
    }

    /// <inheritdoc />
    public bool SendShortcut(DesktopShortcut shortcut)
    {
        var key = shortcut switch
        {
            DesktopShortcut.TaskView => TabKey,
            DesktopShortcut.Next => RightKey,
            DesktopShortcut.Previous => LeftKey,
            DesktopShortcut.Create => CreateKey,
            _ => (ushort)0,
        };
        if (Volatile.Read(ref _disposed) != 0 || key == 0 || HasPressedModifier(key))
        {
            return false;
        }

        Span<DesktopKey> events = stackalloc DesktopKey[MaximumInputs];
        var count = 0;
        var control = shortcut != DesktopShortcut.TaskView;
        var extended = key is RightKey or LeftKey;
        events[count] = new(WindowsKey, false, true);
        count++;
        if (control)
        {
            events[count] = new(ControlKey, false, false);
            count++;
        }

        events[count] = new(key, false, extended);

        count++;
        events[count] = new(key, true, extended);
        count++;
        if (control)
        {
            events[count] = new(ControlKey, true, false);
            count++;
        }

        events[count] = new(WindowsKey, true, true);

        count++;
        var inserted = _api.SendInputs(events[..count]);
        if (inserted == (uint)count)
        {
            return true;
        }

        if (inserted != 0)
        {
            ReleaseShortcut(key, control, extended);
        }

        return false;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        if (_initialized)
        {
            _api.UninitializeApartment();
        }
    }

    /// <summary>Queries membership with the caller's unavailable-identity policy.</summary>
    /// <param name="window">The target window.</param>
    /// <param name="fallback">The result when desktop identity is unavailable.</param>
    /// <returns>The confirmed membership or the supplied fallback.</returns>
    private bool QueryCurrent(nint window, bool fallback)
    {
        if (Volatile.Read(ref _disposed) != 0 || !_initialized || _api.CreateManager(out var manager) < 0 || manager == 0)
        {
            return fallback;
        }

        try
        {
            return _api.IsCurrent(manager, window, out var current) < 0 ? fallback : current != 0;
        }
        finally
        {
            _api.Release(manager);
        }
    }

    /// <summary>Checks ownership before moving a shell surface.</summary>
    /// <param name="shellWindow">The owned surface.</param>
    /// <param name="foreground">The external window.</param>
    /// <returns>Whether both owners satisfy the documented move contract.</returns>
    private bool CanFollow(nint shellWindow, nint foreground)
    {
        var ownProcess = (uint)Environment.ProcessId;
        var foregroundProcess = _api.GetProcessId(foreground);
        return _api.GetProcessId(shellWindow) == ownProcess && foregroundProcess != 0 && foregroundProcess != ownProcess;
    }

    /// <summary>Preserves physical modifier and target-key state.</summary>
    /// <param name="key">The requested action key.</param>
    /// <returns>Whether any conflicting key is held.</returns>
    private bool HasPressedModifier(ushort key)
    {
        var modifiers = (ushort)_api.KeyState(WindowsKey) | (ushort)_api.KeyState(RightWindowsKey) | (ushort)_api.KeyState(ControlKey);
        var other = (ushort)_api.KeyState(ShiftKey) | (ushort)_api.KeyState(AltKey) | (ushort)_api.KeyState(key);
        return ((modifiers | other) & KeyDownMask) != 0;
    }

    /// <summary>Best-effort releases an interrupted shortcut without replaying it.</summary>
    /// <param name="key">The requested action key.</param>
    /// <param name="control">Whether Control was included.</param>
    /// <param name="extended">Whether the action key is extended.</param>
    private void ReleaseShortcut(ushort key, bool control, bool extended)
    {
        Span<DesktopKey> releases = stackalloc DesktopKey[MaximumInputs];
        var count = 0;
        releases[count] = new(key, true, extended);
        count++;
        if (control)
        {
            releases[count] = new(ControlKey, true, false);
            count++;
        }

        releases[count] = new(WindowsKey, true, true);

        count++;
        _ = _api.SendInputs(releases[..count]);
    }
}
