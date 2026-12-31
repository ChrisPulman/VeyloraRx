// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static VeyloraRx.NativeMethods;

namespace VeyloraRx;

/// <summary>Shares the icon cache, drive index and UI queue across independent top-level browsers.</summary>
internal sealed partial class Desktop
{
    /// <summary>Live file windows, addressed by their own top-level handles.</summary>
    private readonly Dictionary<nint, ExplorerWindow> _explorers = [];

    /// <summary>Creates a browser without starting another shell, recovery guard or drive scan.</summary>
    /// <param name="directory">Initial directory or an empty drive overview.</param>
    /// <returns>New window controller.</returns>
    internal ExplorerWindow OpenExplorer(string directory)
    {
        const uint AppWindow = 0x40000;
        const uint Resizable = 0x02CF0000;
        const int Width = 1320;
        const int Height = 822;
        const int Cascade = 22;
        const int Steps = 4;
        const string Title = "VeyloraRx File Explorer";
        var area = _active.WorkArea;
        var bounds = (Metrics with { Width = Width, Height = Height }).Popup(area, _active.Dpi);
        var offset = Px(Cascade) * (_explorers.Count % Steps);
        var x = bounds.Left + Math.Min(offset, Math.Max(0, area.Right - bounds.Right));
        var y = bounds.Top + Math.Min(offset, Math.Max(0, area.Bottom - bounds.Bottom));
        var handle = AttachWindow(CreateWindowEx(AppWindow, "Static", Title, Resizable, x, y, bounds.Right - bounds.Left, bounds.Bottom - bounds.Top, 0, 0, 0, 0));
        var browser = new ExplorerWindow(this, handle);
        _explorers.Add(handle, browser);
        try
        {
            browser.Initialize(directory);
            return browser;
        }
        catch
        {
            browser.Dispose();
            throw;
        }
    }

    /// <summary>Closes the compact view after handing its location to an independent browser.</summary>
    private void ExpandFiles()
    {
        _ = OpenExplorer(_directory);
        State.Close();
    }

    /// <summary>Ends subscriptions before destroying the shell host.</summary>
    private void CloseExplorers()
    {
        foreach (var explorer in _explorers.Values)
        {
            explorer.Dispose();
        }
    }
}
