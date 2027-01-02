// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveUI.Primitives.Signals;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx;

/// <summary>Shares the icon cache, drive index and UI queue across independent top-level browsers.</summary>
internal sealed partial class Desktop
{
    /// <summary>Reports whether an icon miss could evict another entry.</summary>
    private readonly Signal<bool> _iconChanges = new();

    /// <summary>Publishes the shared transfer label on the UI thread.</summary>
    private readonly Signal<string> _transferProgress = new();

    /// <summary>Delivers completion and optional rename information to each live view.</summary>
    private readonly Signal<(string? Error, string Source, string? Renamed)> _transferCompletion = new();

    /// <summary>Live file windows, addressed by their own top-level handles.</summary>
    private readonly Dictionary<nint, ExplorerWindow> _explorers = [];

    /// <summary>Gets the independent windows for dispatch by their native handles.</summary>
    internal IReadOnlyDictionary<nint, ExplorerWindow> Explorers => _explorers;

    /// <summary>Creates a browser without starting another shell, recovery guard or drive scan.</summary>
    /// <param name="directory">Initial directory or an empty drive overview.</param>
    /// <param name="additional">Additional folders to open as inactive tabs.</param>
    /// <param name="focus">Optional child to locate in the first folder.</param>
    /// <returns>New window controller.</returns>
    internal ExplorerWindow OpenExplorer(string directory, ReadOnlySpan<string> additional = default, FolderFocus? focus = null)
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
            browser.Initialize(directory, additional, focus);
            return browser;
        }
        catch
        {
            browser.Dispose();
            throw;
        }
    }

    /// <summary>Opens a bounded selection in one independent window without launching files.</summary>
    /// <param name="folders">All folders from one validated selection.</param>
    /// <param name="focus">Optional child to select in the active tab.</param>
    /// <returns>Empty on success, otherwise an error for the invoking view.</returns>
    private string OpenFolderWindow(ReadOnlySpan<string> folders, FolderFocus? focus = null)
    {
        if (folders.IsEmpty)
        {
            return "Select up to eight folders or drives.";
        }

        try
        {
            _ = OpenExplorer(folders[0], folders[1..], focus);
            return string.Empty;
        }
        catch (Exception error) when (error is IOException or System.ComponentModel.Win32Exception)
        {
            return $"Could not open a file window. {error.Message}";
        }
    }

    /// <summary>Closes the compact view after handing its location to an independent browser.</summary>
    private void ExpandFiles()
    {
        var error = OpenFolderWindow([_directory]);
        if (error.Length == 0)
        {
            State.Close();
            return;
        }

        _model.AddAlert(error);
        Open(Core.ShellPage.Notifications);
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
