// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Windows;

/// <summary>Filters catalogue tasks and applies identity-checked native placements.</summary>
[System.Diagnostics.DebuggerDisplay("Windows workspace layout platform")]
internal sealed class NativeLayoutPlatform : IWindowLayoutPlatform
{
    /// <summary>Defines normal placement without activation.</summary>
    private const uint ShowWithoutActivation = 4;

    /// <summary>Defines bounded asynchronous cross-thread placement.</summary>
    private const uint AsyncPlacement = 4;

    /// <summary>Shares an immutable result for unavailable snap targets.</summary>
    private static readonly LayoutWorkspace EmptyWorkspace = new(0, default, 0, 0, []);

    /// <summary>Stores the placement calls.</summary>
    private readonly ILayoutNativeApi _api;

    /// <summary>Stores the existing task filter.</summary>
    private readonly WindowCatalog _catalog;

    /// <summary>Stores current-desktop queries.</summary>
    private readonly IVirtualDesktopPlatform _desktops;

    /// <summary>Initializes a new instance of the <see cref="NativeLayoutPlatform"/> class.</summary>
    /// <param name="api">The placement calls.</param>
    /// <param name="catalog">The existing task catalogue.</param>
    /// <param name="desktops">The current-desktop queries.</param>
    internal NativeLayoutPlatform(ILayoutNativeApi api, WindowCatalog catalog, IVirtualDesktopPlatform desktops)
    {
        _api = api;
        _catalog = catalog;
        _desktops = desktops;
    }

    /// <inheritdoc />
    public LayoutWorkspace Capture(nint anchor)
    {
        var selected = anchor != 0 && _api.IsWindow(anchor) ? anchor : _api.Foreground();
        var monitor = _api.Monitor(selected);
        if (monitor == 0 || !_api.ReadMonitor(monitor, out var info) || !IsValidWorkArea(info))
        {
            return new(monitor, default, 0, 0, []);
        }

        var targets = new List<LayoutTarget>();
        foreach (var window in _catalog.GetWindows())
        {
            if (!IsCandidate(window, monitor))
            {
                continue;
            }

            if (_api.ReadPlacement((nint)window.Handle, out var placement) && IsValidPlacement(placement))
            {
                targets.Add(new(window, placement, _api.UsesScreenCoordinates((nint)window.Handle)));
            }
        }

        var work = info.Work;
        return new(monitor, new(work.Left, work.Top, work.Right, work.Bottom), work.Left - info.Monitor.Left, work.Top - info.Monitor.Top, targets);
    }

    /// <inheritdoc />
    public LayoutWorkspace Capture(WindowItem item)
    {
        var window = (nint)item.Handle;
        var target = new LayoutTarget(item, default, false);
        if (!CanCapture(in target))
        {
            return EmptyWorkspace;
        }

        var monitor = _api.Monitor(window);
        if (monitor == 0 || !_api.ReadMonitor(monitor, out var info) || !_api.ReadPlacement(window, out var placement) || !IsValidPlacement(placement) || !IsValidWorkArea(info))
        {
            return EmptyWorkspace;
        }

        var work = info.Work;
        target = new(item, placement, _api.UsesScreenCoordinates(window));
        return new(monitor, new(work.Left, work.Top, work.Right, work.Bottom), work.Left - info.Monitor.Left, work.Top - info.Monitor.Top, [target]);
    }

    /// <inheritdoc />
    public bool Apply(in LayoutTarget target, in LayoutRectangle rectangle, LayoutWorkspace workspace)
    {
        var window = (nint)target.Window.Handle;
        if (!CanPlace(in target, workspace) || !IsWithinWorkArea(in rectangle, workspace.Area))
        {
            return false;
        }

        var offsetX = target.ScreenCoordinates ? 0 : workspace.OffsetX;
        var offsetY = target.ScreenCoordinates ? 0 : workspace.OffsetY;
        if (!CanConvertCoordinates(in rectangle, offsetX, offsetY))
        {
            return false;
        }

        var placement = target.Placement;
        placement.Flags = AsyncPlacement;
        placement.ShowCommand = ShowWithoutActivation;
        placement.NormalPosition = new() { Left = rectangle.Left - offsetX, Top = rectangle.Top - offsetY, Right = rectangle.Right - offsetX, Bottom = rectangle.Bottom - offsetY };
        return _api.SetPlacement(window, placement);
    }

    /// <inheritdoc />
    public bool Restore(in LayoutTarget target)
    {
        var placement = target.Placement;
        placement.Flags |= AsyncPlacement;
        return IsSameTarget(in target) && IsValidPlacement(placement) && _desktops.IsKnownCurrent((nint)target.Window.Handle) && _api.SetPlacement((nint)target.Window.Handle, placement);
    }

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _desktops.Dispose();

    /// <summary>Checks that a complete native placement can be safely restored.</summary>
    /// <param name="placement">The captured placement.</param>
    /// <returns>Whether its ABI size and normal perimeter are valid.</returns>
    private static bool IsValidPlacement(NativeMethods.WindowPlacement placement) => placement.Length == System.Runtime.CompilerServices.Unsafe.SizeOf<NativeMethods.WindowPlacement>()
        && placement.NormalPosition.Right > placement.NormalPosition.Left && placement.NormalPosition.Bottom > placement.NormalPosition.Top;

    /// <summary>Validates monitor perimeters and their workspace coordinate offsets.</summary>
    /// <param name="information">The native monitor snapshot.</param>
    /// <returns>Whether the work area is valid and its offsets fit native coordinates.</returns>
    private static bool IsValidWorkArea(NativeMethods.MonitorInfo information)
    {
        var work = information.Work;
        var offsetX = (long)work.Left - information.Monitor.Left;
        var offsetY = (long)work.Top - information.Monitor.Top;
        return work.Right > work.Left && work.Bottom > work.Top && offsetX >= 0 && offsetX <= int.MaxValue && offsetY >= 0 && offsetY <= int.MaxValue
            && work.Right <= information.Monitor.Right && work.Bottom <= information.Monitor.Bottom;
    }

    /// <summary>Checks a requested perimeter against its captured monitor work area.</summary>
    /// <param name="rectangle">The requested screen perimeter.</param>
    /// <param name="area">The captured work area.</param>
    /// <returns>Whether the rectangle is positive and contained.</returns>
    private static bool IsWithinWorkArea(in LayoutRectangle rectangle, in LayoutRectangle area) => rectangle.Right > rectangle.Left && rectangle.Bottom > rectangle.Top
        && rectangle.Left >= area.Left && rectangle.Top >= area.Top && rectangle.Right <= area.Right && rectangle.Bottom <= area.Bottom;

    /// <summary>Checks workspace coordinate conversion without integer wraparound.</summary>
    /// <param name="rectangle">The requested screen perimeter.</param>
    /// <param name="offsetX">The horizontal workspace offset.</param>
    /// <param name="offsetY">The vertical workspace offset.</param>
    /// <returns>Whether all converted coordinates fit native integers.</returns>
    private static bool CanConvertCoordinates(in LayoutRectangle rectangle, int offsetX, int offsetY) => (long)rectangle.Left - offsetX >= int.MinValue
        && (long)rectangle.Right - offsetX <= int.MaxValue && (long)rectangle.Top - offsetY >= int.MinValue && (long)rectangle.Bottom - offsetY <= int.MaxValue;

    /// <summary>Rejects incomplete native identities before sizing the grid or retaining undo data.</summary>
    /// <param name="window">Catalogue snapshot.</param>
    /// <returns>Whether the external window has full process and thread metadata.</returns>
    private static bool HasIdentity(WindowItem window) => window.Handle != 0 && window.ProcessId != 0 && window.ProcessId != (uint)Environment.ProcessId
        && window.ProcessStartTime > 0 && window.ThreadId != 0;

    /// <summary>Filters tasks before requesting their native placements.</summary>
    /// <param name="window">Catalogue snapshot.</param>
    /// <param name="monitor">Selected display.</param>
    /// <returns>Whether the task belongs to this workspace.</returns>
    private bool IsCandidate(WindowItem window, long monitor) => !window.IsMinimized && HasIdentity(window)
        && _api.Monitor((nint)window.Handle) == monitor && _desktops.IsKnownCurrent((nint)window.Handle);

    /// <summary>Rejects vanished, recycled and same-process targets.</summary>
    /// <param name="target">The captured target.</param>
    /// <returns>Whether the external task identity still matches.</returns>
    private bool IsSameTarget(in LayoutTarget target) => HasIdentity(target.Window)
        && _api.IsWindow((nint)target.Window.Handle)
        && _api.GetProcessId((nint)target.Window.Handle) == target.Window.ProcessId && _catalog.IsCurrent(target.Window);

    /// <summary>Checks complete identity and current-desktop eligibility for direct capture.</summary>
    /// <param name="target">The selected task.</param>
    /// <returns>Whether the live task is eligible.</returns>
    private bool CanCapture(in LayoutTarget target) => IsSameTarget(in target)
        && !_api.IsMinimized((nint)target.Window.Handle) && _desktops.IsKnownCurrent((nint)target.Window.Handle);

    /// <summary>Revalidates a captured task immediately before placement.</summary>
    /// <param name="target">The captured task.</param>
    /// <param name="workspace">The original monitor workspace.</param>
    /// <returns>Whether placement is still valid.</returns>
    private bool CanPlace(in LayoutTarget target, LayoutWorkspace workspace) => IsSameTarget(in target) && IsValidPlacement(target.Placement)
        && !_api.IsMinimized((nint)target.Window.Handle) && _api.Monitor((nint)target.Window.Handle) == workspace.Monitor && _desktops.IsKnownCurrent((nint)target.Window.Handle);
}
