// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Core;
using VeyloraRx.Windows;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx;

/// <summary>Resolves icons only for visible targets, with native dimensions per monitor.</summary>
internal sealed partial class Desktop
{
    /// <summary>Signals that one or more visible icons are available.</summary>
    internal const uint IconsMessage = 0x8007;

    /// <summary>The small symbol size in logical pixels.</summary>
    private const int SmallPixels = 24;

    /// <summary>The large preview size in logical pixels.</summary>
    private const int PreviewPixels = 48;

    /// <summary>Uses the installed shell's own application image.</summary>
    private static readonly string ExplorerPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");

    /// <summary>Uses the system Task Manager image for the native handoff.</summary>
    private static readonly string ManagerPath = Path.Combine(Environment.SystemDirectory, "Taskmgr.exe");

    /// <summary>Coalesces a burst of worker completions into one redraw.</summary>
    private int _iconsPosted;

    /// <summary>Only borrows cached images while servicing a synchronous icon redraw.</summary>
    private bool _paintingCachedIcons;

    /// <summary>Only allow known system executables and rows representing file targets.</summary>
    /// <param name="row">The selected command.</param>
    /// <returns>The local icon source, if applicable.</returns>
    internal static string? IconPath(in Tile row) => row.Remote || row.Redirected ? null : row.Verb switch
    {
        LaunchVerb or ShelfVerb or "file" or "browse" => row.Target,
        "explorer" => ExplorerPath,
        "control" or ShellModel.NativeVerb => row.Target switch
        {
            "task-manager" => ManagerPath,
            "screenshot" => $"{PackageCatalog.Prefix}Microsoft.ScreenSketch_8wekyb3d8bbwe!App",
            "gamebar" => $"{PackageCatalog.Prefix}Microsoft.XboxGamingOverlay_8wekyb3d8bbwe!App",
            "security" => $"{PackageCatalog.Prefix}Microsoft.SecHealthUI_8wekyb3d8bbwe!SecHealthUI",
            _ => WindowsShortcuts.ShellIcons.ContainsKey(row.Target) ? row.Target : WindowsShortcuts.Tools.GetValueOrDefault(row.Target),
        },
        _ => null,
    };

    /// <summary>Shares a single association icon per format when a preview is unnecessary.</summary>
    /// <param name="row">Visible file or folder.</param>
    /// <param name="pixels">Physical size.</param>
    /// <param name="thumbnails">Whether the owning window permits previews.</param>
    /// <returns>A canonical extension or the normal icon target.</returns>
    internal static string? FileIconKey(in Tile row, int pixels, bool thumbnails)
    {
        var path = IconPath(row);
        if (row.Verb != "file")
        {
            return path;
        }

        if (row.Target.StartsWith(@"\\", StringComparison.Ordinal) || row.Target.StartsWith("//", StringComparison.Ordinal))
        {
            path = null;
        }

        var typeOnly = path is null || !thumbnails || pixels is < CachedThumbnail.Minimum or > CachedThumbnail.Maximum;
        return CachedThumbnail.Association(Path.GetExtension(row.Target.AsSpan()), typeOnly) ?? path;
    }

    /// <summary>Allows another worker completion to retry delivery after window loss or queue saturation.</summary>
    /// <param name="panel">Destination window for the redraw.</param>
    /// <param name="posted">Shared flag cleared when the UI processes the notification.</param>
    internal static void PostIcons(nint panel, ref int posted)
    {
        if (panel != 0 && Interlocked.Exchange(ref posted, 1) == 0 && PostMessage(panel, IconsMessage, 0, 0) == 0)
        {
            Volatile.Write(ref posted, 0);
        }
    }

    /// <summary>Schedules a nonblocking notification on the window thread.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void IconsReady() => PostIcons(Panel, ref _iconsPosted);

    /// <summary>Invalidates the visible list, preview and populated dock buttons.</summary>
    private void RepaintIcons()
    {
        Volatile.Write(ref _iconsPosted, 0);
        if (_icons.ConsumeGroupChanges())
        {
            UpdateDock();
        }

        var full = _icons.AtCapacity;
        _iconChanges.OnNext(full);

        if (State.IsOpen)
        {
            PaintIconTarget(Panel, full);
            PaintIconTarget(ListWindow, full);
        }

        foreach (var strip in _strips)
        {
            for (var i = 0; i < strip.Slots && strip.Tasks[i] != default; i++)
            {
                PaintIconTarget(strip.Buttons[i], full);
            }
        }
    }

    /// <summary>Prevents a full cache from feeding new work back into its own completion handler.</summary>
    /// <param name="target">Visible owner-drawn window.</param>
    /// <param name="full">Whether a miss would evict another visible item.</param>
    private void PaintIconTarget(nint target, bool full)
    {
        // Preserve normal demand loading when scroll, navigation or exposure already scheduled a paint.
        if (!full || GetUpdateRect(target, 0, 0) != 0)
        {
            _ = InvalidateRect(target, 0, 0);
            return;
        }

        var previous = _paintingCachedIcons;
        _paintingCachedIcons = true;
        try
        {
            _ = InvalidateRect(target, 0, 0);
            _ = UpdateWindow(target);
        }
        finally
        {
            _paintingCachedIcons = previous;
        }
    }

    /// <summary>Restricts file lookups to actionable rows with a well-defined target.</summary>
    /// <param name="row">The visible result.</param>
    /// <param name="logicalSize">The preferred logical size.</param>
    /// <param name="index">Visible row in the compact list.</param>
    /// <returns>A borrowed icon for one draw operation.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private ApplicationIcon? RowIcon(in Tile row, int logicalSize, int index)
    {
        var pixels = Px(logicalSize);
        return State.Page == ShellPage.Files
            ? FileRowIcon(row, _files, index, pixels, _compactThumbnails)
            : TargetIcon(row.Window, IconPath(row), pixels);
    }

    /// <summary>Uses snapshot versions only for preview requests.</summary>
    /// <param name="row">Visible file or folder.</param>
    /// <param name="view">Current projection.</param>
    /// <param name="index">Visible index.</param>
    /// <param name="pixels">Physical size.</param>
    /// <param name="thumbnails">Current window preference.</param>
    /// <returns>A borrowed icon or null while pending.</returns>
    private ApplicationIcon? FileRowIcon(in Tile row, FolderView view, int index, int pixels, bool thumbnails)
    {
        if (row.Verb == BrowseItem && view.IsOrdinaryFolder(index))
        {
            return TargetIcon(null, ApplicationIconApi.FolderKey, pixels);
        }

        var key = FileIconKey(row, pixels, thumbnails);
        var perFile = ReferenceEquals(key, row.Target);
        var version = thumbnails && perFile ? view.ImageVersion(index, pixels) : default;
        return TargetIcon(row.Window, key, pixels, version, perFile);
    }

    /// <summary>Retains shared application and association icons across file browser sessions.</summary>
    private void ReleaseUnusedFileIcons()
    {
        if (_feed is null && _explorers.Count == 0)
        {
            _icons.ReleaseFileIcons();
        }
    }

    /// <summary>Uses the owning process identity for running windows and paths for saved items.</summary>
    /// <param name="window">The running window, when available.</param>
    /// <param name="path">The file or shortcut for a dormant item.</param>
    /// <param name="pixels">The physical size.</param>
    /// <param name="version">Thumbnail stamp from the visible folder entry.</param>
    /// <param name="fileOnly">Whether the individual path can be retired with the last browser.</param>
    /// <returns>An owned cache entry's handle or null when a fallback should be drawn.</returns>
    private ApplicationIcon? TargetIcon(WindowItem? window, string? path, int pixels, (long Modified, long Size) version = default, bool fileOnly = false)
    {
        var source = window?.ExecutablePath ?? path;
        if (source is null)
        {
            return null;
        }

        return _paintingCachedIcons
            ? _icons.Peek(window, source, pixels, version, fileOnly)
            : _icons.Get(window, source, pixels, Environment.TickCount64, version, fileOnly);
    }
}
