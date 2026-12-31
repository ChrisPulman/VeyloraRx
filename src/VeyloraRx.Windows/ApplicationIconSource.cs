// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Windows;

/// <summary>Acquires owned icons on a background worker.</summary>
[System.Diagnostics.DebuggerDisplay("Application icon source")]
internal sealed class ApplicationIconSource
{
    /// <summary>Largest supported icon dimension.</summary>
    private const int MaximumPixels = 256;

    /// <summary>Small2 window icon selector.</summary>
    private const int Small2 = 2;

    /// <summary>Small class icon selector.</summary>
    private const int SmallClass = -34;

    /// <summary>Large class icon selector.</summary>
    private const int LargeClass = -14;

    /// <summary>Threshold for large icons.</summary>
    private const int LargePixels = 32;

    /// <summary>Supplies native operations.</summary>
    private readonly IApplicationIconApi _api;

    /// <summary>Initializes a new instance of the <see cref="ApplicationIconSource"/> class.</summary>
    internal ApplicationIconSource()
        : this(new ApplicationIconApi())
    {
    }

    /// <summary>Initializes a new instance of the <see cref="ApplicationIconSource"/> class.</summary>
    /// <param name="api">The native boundary.</param>
    internal ApplicationIconSource(IApplicationIconApi api) => _api = api;

    /// <summary>Loads one owned icon.</summary>
    /// <param name="window">Optional live window identity.</param>
    /// <param name="path">The local file path.</param>
    /// <param name="pixels">Requested dimension.</param>
    /// <returns>The owned icon or null.</returns>
    internal ApplicationIcon? Load(WindowItem? window, string path, int pixels)
    {
        if (pixels is < 1 or > MaximumPixels)
        {
            return null;
        }

        var windowIcon = window is null ? null : LoadWindow(window, pixels);
        if (windowIcon is not null)
        {
            return windowIcon;
        }

        var fileIcon = _api.FileIcon(path, pixels);
        return fileIcon == 0 ? null : new(fileIcon, _api.Release);
    }

    /// <summary>Copies a live window icon.</summary>
    /// <param name="window">The window identity.</param>
    /// <param name="pixels">Requested dimension.</param>
    /// <returns>An owned copy.</returns>
    private ApplicationIcon? LoadWindow(WindowItem window, int pixels)
    {
        if (!_api.IsCurrent(window))
        {
            return null;
        }

        ReadOnlySpan<int> kinds = pixels > LargePixels ? [1, Small2, 0, LargeClass, SmallClass] : [Small2, 0, 1, SmallClass, LargeClass];
        foreach (var kind in kinds)
        {
            var borrowed = kind >= 0 ? _api.WindowIcon((nint)window.Handle, kind) : _api.ClassIcon((nint)window.Handle, kind);
            if (!_api.IsCurrent(window))
            {
                break;
            }

            if (borrowed == 0)
            {
                continue;
            }

            var owned = _api.Copy(borrowed, pixels);
            if (owned == 0)
            {
                continue;
            }

            if (_api.IsCurrent(window))
            {
                return new(owned, _api.Release);
            }

            _ = _api.Release(owned);
            break;
        }

        return null;
    }
}
