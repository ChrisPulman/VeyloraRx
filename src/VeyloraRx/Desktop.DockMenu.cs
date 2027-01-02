// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Windows;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx;

/// <summary>Routes native context clicks to the captured application windows.</summary>
internal sealed partial class Desktop
{
    /// <summary>Captures the displayed group before entering the native menu loop.</summary>
    /// <param name="task">Representative window.</param>
    /// <param name="count">Displayed count.</param>
    /// <param name="monitor">Owning monitor.</param>
    /// <returns>Windows eligible for normal close requests.</returns>
    internal List<WindowItem> CaptureGroup(WindowItem task, int count, long monitor)
    {
        var targets = new List<WindowItem>(count) { task };
        if (count > 1)
        {
            foreach (var item in _model.Windows)
            {
                if (item.Handle != task.Handle && WindowCatalog.SameApplication(task, item)
                    && (_strips.Count == 1 || MonitorForWindow((nint)item.Handle) == monitor))
                {
                    targets.Add(item);
                }
            }
        }

        return targets;
    }

    /// <summary>Receives a context request from a list or a running application button.</summary>
    /// <param name="owner">Receiving surface.</param>
    /// <param name="child">Source control.</param>
    /// <param name="data">Signed screen coordinates or the keyboard sentinel.</param>
    private void ContextMenu(nint owner, nint child, nint data)
    {
        if (child == ListWindow)
        {
            CompactContext(data);
            return;
        }

        var strip = StripFor(owner);
        var entry = DockTask(strip, (uint)GetDlgCtrlID(child));
        if (GetParent(child) != owner || entry.Task is not { } task || !CanTrackContext())
        {
            return;
        }

        var targets = CaptureGroup(task, entry.Count, strip!.Monitor.Handle);
        if (targets.Count != entry.Count)
        {
            return;
        }

        var command = TaskPopup(owner, child, data, targets);
        if (command == 0 || DockTask(StripFor(owner), (uint)GetDlgCtrlID(child)) != entry)
        {
            return;
        }

        if (command <= targets.Count)
        {
            _ = _tasks.Close(targets[command - 1]);
            return;
        }

        foreach (var target in targets)
        {
            _ = _tasks.Close(target);
        }
    }

    /// <summary>Offers normal close requests while preserving application save prompts.</summary>
    /// <param name="owner">Dock handle.</param>
    /// <param name="child">Button handle.</param>
    /// <param name="data">Context coordinates.</param>
    /// <param name="targets">Captured window order.</param>
    /// <returns>Selected one-based position, group command or zero.</returns>
    private int TaskPopup(nint owner, nint child, nint data, List<WindowItem> targets)
    {
        const int WordBits = 16;
        const uint Separator = 0x800;
        var menu = CreateFileMenu();
        if (menu == 0)
        {
            return 0;
        }

        try
        {
            if (targets.Count == 1)
            {
                _ = AppendMenu(menu, 0, 1, "&Close window");
            }
            else
            {
                for (var i = 0; i < targets.Count; i++)
                {
                    var caption = targets[i].Title.Replace("&", "&&", StringComparison.Ordinal);
                    _ = AppendMenu(menu, 0, (nuint)(i + 1), $"Close {caption}");
                }

                _ = AppendMenu(menu, Separator, 0, string.Empty);
                _ = AppendMenu(menu, 0, (nuint)(targets.Count + 1), "Close &all windows");
            }

            if (data == -1)
            {
                _ = GetWindowRect(child, out var bounds);
                return TrackContext(menu, bounds.Left, bounds.Bottom, owner);
            }

            return TrackContext(menu, (short)data, (short)(data >> WordBits), owner);
        }
        finally
        {
            _ = DestroyMenu(menu);
        }
    }
}
