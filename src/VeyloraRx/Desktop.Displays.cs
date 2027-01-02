// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using VeyloraRx.Core;
using VeyloraRx.Layout;
using VeyloraRx.Windows;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx;

/// <summary>Reconciles native monitor windows with display, focus and workspace events on the STA.</summary>
internal sealed partial class Desktop
{
    /// <summary>Defines the desktops button.</summary>
    internal const int DesktopsButton = 104;

    /// <summary>Defines the display button.</summary>
    internal const int DisplayButton = 107;

    /// <summary>Defines the all displays.</summary>
    private const string AllDisplays = "All";

    /// <summary>Defines the primary display.</summary>
    private const string PrimaryDisplay = "Primary";

    /// <summary>Defines the active display.</summary>
    private const string ActiveDisplay = "Active";

    /// <summary>Defines the close button.</summary>
    private const int CloseButton = 105;

    /// <summary>Defines the action button.</summary>
    private const int ActionButton = 106;

    /// <summary>Defines the surface top.</summary>
    private const int SurfaceTop = -1;

    /// <summary>Protects the reusable projection while native button updates dispatch messages.</summary>
    private bool _updatingDocks;

    /// <summary>Requests one fresh pass after a nested dock update.</summary>
    private bool _docksPending;

    /// <summary>Gets the metrics.</summary>
    private ViewMetrics Metrics => ViewMetrics.Resolve(_model.Settings.Layout);

    /// <summary>Coalesces changes to theme, work area and monitor topology.</summary>
    /// <param name="message">The message.</param>
    /// <param name="word">The word.</param>
    private void RequestLayout(uint message, nuint word)
    {
        const uint SettingsChanged = 0x1A;
        const uint WorkArea = 0x2F;
        if (Volatile.Read(ref _arranging) != 0 || _pendingLayout || Bar == 0 || _disposed != 0)
        {
            return;
        }

        if (message == SettingsChanged && word == WorkArea && _recovery.IsActive)
        {
            return;
        }

        _pendingLayout = PostMessage(Bar, LayoutMessage, 0, 0) != 0;
    }

    /// <summary>Reuses existing display strips and releases any detached ones.</summary>
    /// <exception cref="InvalidOperationException">Windows reported no attached display.</exception>
    private void ReconcileDisplays()
    {
        _screens = EnumerateDisplays();
        if (_screens.Length == 0)
        {
            Reveal();
            throw new InvalidOperationException("No display is available.");
        }

        _active = Screen(_active.Handle == 0 ? MonitorTopology.ForPointer() : _active.Handle);
        var all = _model.Settings.Displays == AllDisplays;
        var count = all ? _screens.Length : 1;
        RetireStrips(count);
        for (var i = 0; i < count; i++)
        {
            var monitor = all ? _screens[i] : _active;
            if (i == _strips.Count)
            {
                CreateStrip(monitor);
            }
            else
            {
                _strips[i].Reset(monitor, _model.Settings.Theme);
            }

            _strips[i].Colors.LeftAligned = _model.Settings.WindowsLeftAligned;
            _strips[i].Colors.WindowsSearch = _model.Settings.WindowsSearch;
        }
    }

    /// <summary>Resolves the active monitor with primary fallback.</summary>
    /// <param name="preferred">The preferred.</param>
    /// <returns>The resulting screen value.</returns>
    private DisplayMonitor Screen(long preferred)
    {
        var fallback = _screens[0];
        foreach (var candidate in _screens)
        {
            if (candidate.Primary)
            {
                fallback = candidate;
            }

            if (candidate.Handle == preferred && _model.Settings.Displays != PrimaryDisplay)
            {
                return candidate;
            }
        }

        return fallback;
    }

    /// <summary>Finds the owning monitor strip for a shell surface.</summary>
    /// <param name="window">The window.</param>
    /// <returns>The resulting strip for value.</returns>
    private DisplayStrip? StripFor(nint window)
    {
        foreach (var strip in _strips)
        {
            if (strip.Header == window || strip.Footer == window)
            {
                return strip;
            }
        }

        return null;
    }

    /// <summary>Disposes surplus monitor windows in reverse ownership order.</summary>
    /// <param name="keep">The keep.</param>
    private void RetireStrips(int keep)
    {
        while (_strips.Count > keep)
        {
            var strip = _strips[^1];
            _strips.RemoveAt(_strips.Count - 1);
            ForgetChildren(strip.Header);
            ForgetChildren(strip.Footer);
            strip.Dispose();
        }
    }

    /// <summary>Drops cached captions before destroying a parent window.</summary>
    /// <param name="parent">The parent.</param>
    private void ForgetChildren(nint parent)
    {
        foreach (var handle in _captions.Keys)
        {
            if (GetParent(handle) == parent)
            {
                _ = _captions.Remove(handle);
            }
        }
    }

    /// <summary>Follows the foreground workspace and optional active display.</summary>
    private void SynchronizeWorkspace()
    {
        var front = Foreground();
        if (front == 0 || front == Panel || front == ResumeWindow || StripFor(front) is not null)
        {
            return;
        }

        var monitor = MonitorForWindow(front);
        if (!_revealed && _model.Settings.Displays == ActiveDisplay && _active.Handle != monitor)
        {
            ActivateScreen(monitor);
        }

        if (_desktops.IsCurrent(Bar))
        {
            return;
        }

        foreach (var strip in _strips)
        {
            _ = _desktops.Follow(strip.Header, front);
            _ = _desktops.Follow(strip.Footer, front);
        }

        _ = _desktops.Follow(Panel, front);
        _ = _desktops.Follow(ResumeWindow, front);
    }

    /// <summary>Moves launcher and optional bars to the originating monitor.</summary>
    /// <param name="handle">The handle.</param>
    private void ActivateScreen(long handle)
    {
        var screen = Screen(handle);
        if (screen.Handle == _active.Handle)
        {
            return;
        }

        _active = screen;
        if (_model.Settings.Displays == ActiveDisplay)
        {
            Reposition();
            return;
        }

        using var old = _palette;
        _palette = new(_model.Settings.Theme, screen.Dpi) { LeftAligned = _model.Settings.WindowsLeftAligned, WindowsSearch = _model.Settings.WindowsSearch };
        ArrangePopups();
    }

    /// <summary>Positions the bar and dock on opposite monitor edges.</summary>
    /// <param name="strip">The strip.</param>
    private void ArrangeStrip(DisplayStrip strip)
    {
        var area = _recovery.IsActive ? strip.Monitor.Bounds : strip.Monitor.WorkArea;
        var width = area.Right - area.Left;
        var height = strip.Colors.Scale(Metrics.Strip);
        _ = SetWindowPos(strip.Header, SurfaceTop, area.Left, _model.Settings.DockEdge == "top" ? area.Bottom - height : area.Top, width, height, NoActivate);
        ArrangeBar(strip, width, height);
        SizeDock(strip, _model.Settings.DockAutoHide);
    }

    /// <summary>Registers temporary work area reservations with Explorer.</summary>
    /// <returns>Whether every requested edge retained healthy ownership.</returns>
    private bool ReserveEdges()
    {
        try
        {
            var top = _model.Settings.DockEdge == "top";
            foreach (var strip in _strips)
            {
                if (!ReserveStripEdges(strip, top))
                {
                    return false;
                }
            }

            return CanReserveEdges(verifyExplorer: true);
        }
        catch
        {
            Reveal();
            throw;
        }
    }

    /// <summary>Checks independent recovery around each newly negotiated display edge.</summary>
    /// <param name="strip">The display whose claims are being acquired.</param>
    /// <param name="top">Whether the dock occupies the upper edge.</param>
    /// <returns>Whether all requested claims retained ownership.</returns>
    private bool ReserveStripEdges(DisplayStrip strip, bool top)
    {
        if (!CanReserveEdges())
        {
            return false;
        }

        var display = strip.Monitor.Bounds;
        var size = strip.Colors.Scale(Metrics.Strip);
        strip.Upper = new(_layout, strip.Header, AppBarMessage, top ? AppBarEdge.Bottom : AppBarEdge.Top, size, display);
        if (!CanReserveEdges())
        {
            return false;
        }

        var header = strip.Upper.Bounds;
        ArrangeBar(strip, header.Right - header.Left, header.Bottom - header.Top);
        if (!_model.Settings.DockReserve || _model.Settings.DockAutoHide)
        {
            return true;
        }

        var family = strip.Colors.Family;
        var reserve = family == Settings.ThemeFamily.VeyloraRx
            ? size
            : strip.Colors.Scale(Math.Max(Metrics.Strip, DockStyle.For(family).Height)) + strip.Colors.Scale(DockStyle.For(family).Inset);
        strip.Lower = new(_layout, strip.Footer, AppBarMessage, top ? AppBarEdge.Top : AppBarEdge.Bottom, reserve, display);
        if (!CanReserveEdges())
        {
            return false;
        }

        ArrangeReservedDock(strip, strip.Lower.Bounds);
        return CanReserveEdges();
    }

    /// <summary>Reflows controls after Explorer grants a new appbar rectangle.</summary>
    /// <param name="window">The window.</param>
    /// <param name="message">The message.</param>
    /// <param name="word">The word.</param>
    private void AppBarChanged(nint window, uint message, nuint word)
    {
        var strip = StripFor(window);
        if (strip is null || !_recovery.IsActive || !CanReserveEdges())
        {
            return;
        }

        ApplyReservationChange(strip, window, message, word);
    }

    /// <summary>Applies a new shell grant or releases both edges for a manual retry.</summary>
    /// <param name="strip">Display receiving the notification.</param>
    /// <param name="window">Appbar window.</param>
    /// <param name="message">Callback message.</param>
    /// <param name="word">Shell notification.</param>
    private void ApplyReservationChange(DisplayStrip strip, nint window, uint message, nuint word)
    {
        var reservation = strip.Header == window ? strip.Upper : strip.Lower;
        try
        {
            if (reservation?.HandleMessage(message, word) != true)
            {
                return;
            }
        }
        catch (Exception error)
        {
            Reveal();
            if (error is not (InvalidOperationException or ArgumentOutOfRangeException or System.ComponentModel.Win32Exception))
            {
                throw;
            }

            _model.AddAlert("Windows controls restored after an appbar layout change failed. Resume to retry.");
            return;
        }

        if (!CanReserveEdges())
        {
            return;
        }

        var bounds = reservation.Bounds;
        if (strip.Header == window)
        {
            ArrangeBar(strip, bounds.Right - bounds.Left, bounds.Bottom - bounds.Top);
        }
        else
        {
            ArrangeReservedDock(strip, bounds);
        }
    }

    /// <summary>Recomputes overflow when Explorer changes the available width.</summary>
    /// <param name="strip">The display with an active dock reservation.</param>
    /// <param name="bounds">Negotiated screen rectangle.</param>
    private void ArrangeReservedDock(DisplayStrip strip, DisplayBounds bounds)
    {
        var previous = strip.Slots;
        ArrangeDock(strip, bounds.Right - bounds.Left, bounds.Bottom - bounds.Top);
        if (previous != strip.Slots)
        {
            UpdateDock(strip);
        }
    }

    /// <summary>Recreates DPI and palette resources and renegotiates the work area.</summary>
    private void Reposition()
    {
        StopPanelMotion();
        if (Volatile.Read(ref _releasing) != 0 || Interlocked.Exchange(ref _arranging, 1) != 0)
        {
            return;
        }

        try
        {
            ReleaseEdges();
            if (_recovery.IsActive)
            {
                _ = CanReserveEdges(verifyExplorer: true);
            }
            else if (RevealPending && !_revealed)
            {
                Reveal();
            }

            ReconcileDisplays();
            using var prior = _palette;
            _palette = new(_model.Settings.Theme, _active.Dpi) { LeftAligned = _model.Settings.WindowsLeftAligned, WindowsSearch = _model.Settings.WindowsSearch };
            Arrange();
            if (_recovery.IsActive)
            {
                _ = ReserveEdges();
            }

            if (!_revealed)
            {
                ShowBars();
            }

            foreach (var child in _captions.Keys)
            {
                _ = InvalidateRect(child, 0, 1);
            }

            _ = InvalidateRect(Panel, 0, 1);
        }
        catch
        {
            Reveal();
            throw;
        }
        finally
        {
            Volatile.Write(ref _arranging, 0);
        }
    }

    /// <summary>Coalesces nested updates without overwriting the active dock projection.</summary>
    /// <param name="changed">One resized strip, or all displays for a new snapshot.</param>
    private void UpdateDock(DisplayStrip? changed = null)
    {
        if (_updatingDocks)
        {
            _docksPending = true;
            return;
        }

        _updatingDocks = true;
        try
        {
            do
            {
                _docksPending = false;
                RouteDocks(changed);
                changed = null;
            }
            while (_docksPending);
        }
        finally
        {
            _updatingDocks = false;
        }
    }

    /// <summary>Reads each window's monitor once before updating any native controls.</summary>
    /// <param name="changed">The resized dock or null for a complete refresh.</param>
    private void RouteDocks(DisplayStrip? changed)
    {
        const int StackLimit = 128;
        var windows = _model.Windows;
        var count = _strips.Count > 1 ? windows.Count : 0;
        nint[]? rented = null;
        Span<nint> monitors = count <= StackLimit ? stackalloc nint[count] : (rented = ArrayPool<nint>.Shared.Rent(count)).AsSpan(0, count);
        try
        {
            for (var index = 0; index < count; index++)
            {
                monitors[index] = MonitorForWindow((nint)windows[index].Handle);
            }

            if (changed is not null)
            {
                FillDock(changed, windows, monitors);
                return;
            }

            foreach (var strip in _strips)
            {
                FillDock(strip, windows, monitors);
            }
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<nint>.Shared.Return(rented);
            }
        }
    }

    /// <summary>Fits the current visible tasks into one display dock.</summary>
    /// <param name="strip">The strip.</param>
    /// <param name="windows">The task snapshot paired with the monitor handles.</param>
    /// <param name="monitors">One owner per window, empty for a single shared dock.</param>
    private void FillDock(DisplayStrip strip, IReadOnlyList<WindowItem> windows, ReadOnlySpan<nint> monitors)
    {
        var populated = DockStyle.Populated(strip.Tasks);
        _projection.Start(strip.Slots, _model.Settings.Pins, _icons);
        var fullscreen = false;
        for (var index = 0; index < windows.Count; index++)
        {
            if (!monitors.IsEmpty && monitors[index] != strip.Monitor.Handle)
            {
                continue;
            }

            var task = windows[index];
            if (task.IsActive)
            {
                fullscreen = CoversMonitor(task, strip.Monitor.Bounds);
            }

            _projection.Add(task);
        }

        for (var slot = 0; slot < strip.Buttons.Length; slot++)
        {
            SetTask(strip, slot, _projection[slot]);
        }

        UpdateOverflow(strip, _projection.Overflow);
        ResizeDockPopulation(strip, populated);
        if (strip.Fullscreen == fullscreen)
        {
            return;
        }

        strip.Fullscreen = fullscreen;
        strip.Show(_revealed || fullscreen ? Hide : ShowWithoutActivation);
    }

    /// <summary>Reports overflow directly on the always-available window picker.</summary>
    /// <param name="strip">The display with hidden tasks.</param>
    /// <param name="overflow">Number of additional local windows.</param>
    private void UpdateOverflow(DisplayStrip strip, int overflow)
    {
        if (strip.Overflow == overflow)
        {
            return;
        }

        strip.Overflow = overflow;
        Caption(GetDlgItem(strip.Footer, (int)ShellPage.Windows), overflow == 0 ? "Windows" : $"More  +{overflow}");
    }

    /// <summary>Updates a task button only when its represented window changes.</summary>
    /// <param name="strip">The strip.</param>
    /// <param name="index">The index.</param>
    /// <param name="task">The task.</param>
    private void SetTask(DisplayStrip strip, int index, DockEntry task)
    {
        var button = strip.Buttons[index];
        var previous = strip.Tasks[index];
        if (previous == task)
        {
            return;
        }

        strip.Tasks[index] = task;
        if (task != default)
        {
            Caption(button, task.Caption);
            _ = InvalidateRect(button, 0, 0);
        }

        _ = ShowWindow(button, task == default ? Hide : ShowWithoutActivation);
    }

    /// <summary>Detects a foreground borderless full-screen window.</summary>
    /// <param name="task">The task.</param>
    /// <param name="bounds">The bounds.</param>
    /// <returns>Whether the operation succeeded.</returns>
    private bool CoversMonitor(WindowItem task, DisplayBounds bounds)
    {
        var handle = (nint)task.Handle;
        return !State.IsOpen && !task.IsMinimized && IsZoomed(handle) == 0 && GetWindowRect(handle, out var rect) != 0
            && rect.Left == bounds.Left && rect.Right == bounds.Right && rect.Top == bounds.Top && rect.Bottom == bounds.Bottom;
    }

    /// <summary>Minimizes or activates a window on the selected monitor.</summary>
    /// <param name="strip">The strip.</param>
    /// <param name="slot">The slot.</param>
    private void ToggleTask(DisplayStrip? strip, int slot)
    {
        if (strip is null || slot >= strip.Slots)
        {
            return;
        }

        var entry = strip.Tasks[slot];
        if (entry.Task is { } task)
        {
            if (entry.Count > 1)
            {
                OpenGroup(task);
                return;
            }

            State.Close();
            _ = _tasks.Toggle(task);
        }
        else if (entry.Pin is { } pin)
        {
            InvokeSafely(new(entry.Caption, LaunchVerb, pin));
        }
    }

    /// <summary>Routes header, panel and recovery commands.</summary>
    /// <param name="id">The id.</param>
    private void SurfaceAction(int id)
    {
        switch (id)
        {
            case RevealButton:
            {
                Reveal();
                break;
            }

            case ResumeButton:
            {
                Resume();
                break;
            }

            case QuitButton:
            {
                QuitDesktop();
                break;
            }

            case StatusButton:
            {
                Open(ShellPage.Calendar);
                break;
            }

            case CloseButton or CloseViewButton:
            {
                State.Close();
                break;
            }

            case ActionButton:
            {
                InvokeCurrent();
                break;
            }

            case DesktopsButton:
            {
                Workspace("overview");
                break;
            }

            case PreviousPageButton or NextPageButton:
            {
                ChangePage(id == PreviousPageButton);
                _ = SetFocus(Edit);
                break;
            }

            case DisplayButton:
            {
                if (!OpenSnap(CurrentRow))
                {
                    Open(ShellPage.Layouts);
                }

                break;
            }
        }
    }

    /// <summary>Delegates desktop navigation to Windows.</summary>
    /// <param name="operation">The operation.</param>
    private void Workspace(string operation)
    {
        State.Close();
        var handedOff = operation switch
        {
            "overview" => _desktops.ShowTaskView(),
            "new" => _desktops.Create(),
            "previous" => _desktops.Previous(),
            "next" => _desktops.Next(),
            _ => false,
        };
        if (handedOff)
        {
            return;
        }

        _model.AddAlert("Desktop action unavailable. Open Windows controls and use Win + Tab.");
        Open(ShellPage.Notifications);
    }
}
