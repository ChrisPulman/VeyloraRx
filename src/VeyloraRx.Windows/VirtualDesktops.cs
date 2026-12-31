// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Windows;

/// <summary>Owns documented virtual desktop access on its creating UI thread.</summary>
[System.Diagnostics.DebuggerDisplay("Virtual desktops; disposed = {_disposed}")]
public sealed class VirtualDesktops : IDisposable
{
    /// <summary>Stores the Windows boundary.</summary>
    private readonly IVirtualDesktopPlatform _platform;

    /// <summary>Stores the owning UI thread.</summary>
    private readonly int _ownerThread;

    /// <summary>Tracks completed disposal.</summary>
    private int _disposed;

    /// <summary>Initializes a new instance of the <see cref="VirtualDesktops"/> class.</summary>
    public VirtualDesktops()
        : this(new VirtualDesktopPlatform(new DesktopNativeApi()), Environment.CurrentManagedThreadId)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="VirtualDesktops"/> class.</summary>
    /// <param name="platform">The Windows boundary.</param>
    /// <param name="ownerThread">The creating UI thread.</param>
    internal VirtualDesktops(IVirtualDesktopPlatform platform, int ownerThread)
    {
        _platform = platform;
        _ownerThread = ownerThread;
    }

    /// <summary>Checks current-desktop visibility, preserving visibility if unavailable.</summary>
    /// <param name="window">The top-level window.</param>
    /// <returns>False only when Windows successfully identifies another desktop.</returns>
    public bool IsCurrent(nint window) => !CanUse() || window == 0 || _platform.IsCurrent(window);

    /// <summary>Requires a positive current-desktop result before showing live window content.</summary>
    /// <param name="window">Validated source handle.</param>
    /// <returns>False when Windows cannot verify the desktop.</returns>
    public bool IsKnownCurrent(nint window) => CanUse() && window != 0 && _platform.IsKnownCurrent(window);

    /// <summary>Hands off to Windows Task View.</summary>
    /// <returns>Whether the shortcut was accepted for insertion.</returns>
    public bool ShowTaskView() => CanUse() && _platform.SendShortcut(DesktopShortcut.TaskView);

    /// <summary>Hands off to the next Windows virtual desktop.</summary>
    /// <returns>Whether the shortcut was accepted for insertion.</returns>
    public bool Next() => CanUse() && _platform.SendShortcut(DesktopShortcut.Next);

    /// <summary>Hands off to the previous Windows virtual desktop.</summary>
    /// <returns>Whether the shortcut was accepted for insertion.</returns>
    public bool Previous() => CanUse() && _platform.SendShortcut(DesktopShortcut.Previous);

    /// <summary>Hands off to Windows to create a virtual desktop.</summary>
    /// <returns>Whether the shortcut was accepted for insertion.</returns>
    public bool Create() => CanUse() && _platform.SendShortcut(DesktopShortcut.Create);

    /// <summary>Moves an owned shell surface to the known desktop of an external foreground window.</summary>
    /// <param name="shellWindow">A top-level window owned by this process.</param>
    /// <param name="foreground">An external foreground window.</param>
    /// <returns>Whether the surface is already current or Windows accepted the move.</returns>
    public bool Follow(nint shellWindow, nint foreground) => CanUse() && shellWindow != 0 && foreground != 0 && _platform.Follow(shellWindow, foreground);

    /// <summary>Releases COM state on the creating UI thread.</summary>
    public void Dispose()
    {
        if (Environment.CurrentManagedThreadId != _ownerThread)
        {
            return;
        }

        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            _platform.Dispose();
        }
    }

    /// <summary>Checks the thread and lifetime contract.</summary>
    /// <returns>Whether platform calls are allowed.</returns>
    private bool CanUse() => Volatile.Read(ref _disposed) == 0 && Environment.CurrentManagedThreadId == _ownerThread;
}
