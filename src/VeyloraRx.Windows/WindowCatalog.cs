// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Windows;

/// <summary>Enumerates live task windows and performs explicit user window actions.</summary>
[System.Diagnostics.DebuggerDisplay("WindowCatalog")]
public sealed class WindowCatalog
{
    /// <summary>Provides native window operations.</summary>
    private readonly IWindowSystem _system;

    /// <summary>Initializes a new instance of the <see cref="WindowCatalog"/> class.</summary>
    public WindowCatalog()
        : this(new NativeWindowSystem(new NativeApi()))
    {
    }

    /// <summary>Initializes a new instance of the <see cref="WindowCatalog"/> class.</summary>
    /// <param name="system">The system value.</param>
    internal WindowCatalog(IWindowSystem system) => _system = system;

    /// <summary>Checks whether two tasks have the same known application identity.</summary>
    /// <param name="first">The first task.</param>
    /// <param name="second">The second task.</param>
    /// <returns>Whether application identity, image path, or a nonzero process matches.</returns>
    public static bool SameApplication(WindowItem first, WindowItem second)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        if (first.ApplicationId.Length != 0 && second.ApplicationId.Length != 0)
        {
            return string.Equals(first.ApplicationId, second.ApplicationId, StringComparison.OrdinalIgnoreCase);
        }

        return first.ExecutablePath.Length != 0 && second.ExecutablePath.Length != 0
            ? string.Equals(first.ExecutablePath, second.ExecutablePath, StringComparison.OrdinalIgnoreCase)
            : first.ProcessId != 0 && first.ProcessId == second.ProcessId && first.ProcessStartTime == second.ProcessStartTime;
    }

    /// <summary>Reads current user task windows.</summary>
    /// <returns>The live task snapshot.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public IReadOnlyList<WindowItem> GetWindows() => GetWindows(0);

    /// <summary>Reads visible task windows in native Z order, omitting the supplied shell surface.</summary>
    /// <param name="excludedWindow">The excludedWindow value.</param>
    /// <returns>The operation result.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public IReadOnlyList<WindowItem> GetWindows(nint excludedWindow) => _system.ReadWindows(excludedWindow);

    /// <summary>Restores a minimized task and requests foreground activation. Windows may deny activation.</summary>
    /// <param name="item">The item value.</param>
    /// <returns>The operation result.</returns>
    public bool Activate(WindowItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return IsCurrent(item) && _system.Activate((nint)item.Handle);
    }

    /// <summary>Minimizes the foreground task, otherwise activates it.</summary>
    /// <param name="item">The item value.</param>
    /// <returns>The operation result.</returns>
    public bool Toggle(WindowItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return IsCurrent(item) && (_system.Foreground == (nint)item.Handle ? _system.Minimize((nint)item.Handle) : _system.Activate((nint)item.Handle));
    }

    /// <summary>Posts the normal close request without terminating a process or bypassing save prompts.</summary>
    /// <param name="item">The item value.</param>
    /// <returns>The operation result.</returns>
    public bool Close(WindowItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return IsCurrent(item) && _system.Close((nint)item.Handle);
    }

    /// <summary>Places the task within its nearest monitor work area.</summary>
    /// <param name="item">The item value.</param>
    /// <param name="position">The position value.</param>
    /// <returns>The operation result.</returns>
    public bool Snap(WindowItem item, SnapPosition position)
    {
        ArgumentNullException.ThrowIfNull(item);
        return Enum.IsDefined(position) && IsCurrent(item) && _system.Snap((nint)item.Handle, position);
    }

    /// <summary>Minimizes current eligible tasks without synthetic keyboard input.</summary>
    /// <returns>The operation result.</returns>
    public bool ShowDesktop()
    {
        var succeeded = true;
        foreach (var item in GetWindows())
        {
            succeeded &= IsCurrent(item) && _system.Minimize((nint)item.Handle);
        }

        return succeeded;
    }

    /// <summary>Checks captured native task identity.</summary>
    /// <param name="item">The task snapshot.</param>
    /// <returns>Whether the task still matches.</returns>
    internal bool IsCurrent(WindowItem item) => item.Handle != 0 && item.ProcessId != 0 && _system.GetProcessId((nint)item.Handle) == item.ProcessId
        && (_system is not NativeWindowSystem native || native.MatchesIdentity(item));
}
