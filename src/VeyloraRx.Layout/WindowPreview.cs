// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Layout;

/// <summary>Owns one live DWM thumbnail. Call from the destination window's UI thread.</summary>
[System.Diagnostics.DebuggerDisplay("Window preview")]
public sealed class WindowPreview : IDisposable
{
    /// <summary>Centering divisor.</summary>
    private const int CenterDivisor = 2;

    /// <summary>Native operations.</summary>
    private readonly IWindowPreviewNative _native;

    /// <summary>Serializes lifetime changes.</summary>
    private readonly Lock _gate = new();

    /// <summary>Thumbnail registration.</summary>
    private nint _thumbnail;

    /// <summary>Registered destination.</summary>
    private nint _destination;

    /// <summary>Registered source.</summary>
    private nint _source;

    /// <summary>Last rectangle applied to this registration. A valid fitted image is never empty.</summary>
    private DisplayBounds _applied;

    /// <summary>Whether disposed.</summary>
    private bool _disposed;

    /// <summary>Initializes a new instance of the <see cref="WindowPreview"/> class.</summary>
    public WindowPreview()
        : this(new WindowPreviewNative())
    {
    }

    /// <summary>Initializes a new instance of the <see cref="WindowPreview"/> class.</summary>
    /// <param name="native">Native operations.</param>
    internal WindowPreview(IWindowPreviewNative native) => _native = native;

    /// <summary>Shows a centered aspect-preserving preview without enlarging the source.</summary>
    /// <param name="destination">Owned top-level destination HWND.</param>
    /// <param name="source">Validated top-level source HWND.</param>
    /// <param name="bounds">Physical destination-client coordinates.</param>
    /// <returns>Whether the preview was displayed.</returns>
    public bool Show(nint destination, nint source, DisplayBounds bounds)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var width = (long)bounds.Right - bounds.Left;
            var height = (long)bounds.Bottom - bounds.Top;
            if (!IsValid(destination, source, width, height))
            {
                HideCore();
                return false;
            }

            if (_destination != destination || _source != source)
            {
                HideCore();
                var result = _native.Register(destination, source, out _thumbnail);
                if (result < 0 || _thumbnail == 0)
                {
                    HideCore();
                    return false;
                }

                _destination = destination;
                _source = source;
            }

            if (_native.QuerySize(_thumbnail, out var size) < 0 || size.Width <= 0 || size.Height <= 0)
            {
                HideCore();
                return false;
            }

            var scale = Math.Min(1D, Math.Min((double)width / size.Width, (double)height / size.Height));
            var fittedWidth = Math.Max(1, (int)(size.Width * scale));
            var fittedHeight = Math.Max(1, (int)(size.Height * scale));
            var left = (int)(bounds.Left + ((width - fittedWidth) / CenterDivisor));
            var top = (int)(bounds.Top + ((height - fittedHeight) / CenterDivisor));
            return Apply(new(left, top, left + fittedWidth, top + fittedHeight));
        }
    }

    /// <summary>Hides and unregisters the current thumbnail.</summary>
    public void Hide()
    {
        lock (_gate)
        {
            HideCore();
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            HideCore();
        }
    }

    /// <summary>Checks input geometry and handles.</summary>
    /// <param name="destination">Destination HWND.</param>
    /// <param name="source">Source HWND.</param>
    /// <param name="width">Panel width.</param>
    /// <param name="height">Panel height.</param>
    /// <returns>Whether usable.</returns>
    private static bool IsValid(nint destination, nint source, long width, long height) => destination is not (0 or -1) && source is not (0 or -1) && width > 0 && height > 0;

    /// <summary>Updates DWM only when the placement changes. The compositor keeps the image live.</summary>
    /// <param name="rectangle">Fitted client coordinates.</param>
    /// <returns>Whether the current registration can still be used.</returns>
    private bool Apply(DisplayBounds rectangle)
    {
        if (_applied == rectangle)
        {
            return true;
        }

        var properties = new ThumbnailProperties { Flags = ThumbnailProperties.DisplayFlags, Destination = rectangle, Opacity = byte.MaxValue, Visible = 1 };
        if (_native.Update(_thumbnail, in properties) < 0)
        {
            HideCore();
            return false;
        }

        _applied = rectangle;
        return true;
    }

    /// <summary>Releases the registration while holding the lifetime lock.</summary>
    private void HideCore()
    {
        var thumbnail = _thumbnail;
        _thumbnail = 0;
        _destination = 0;
        _source = 0;
        _applied = default;
        if (thumbnail != 0)
        {
            _native.Unregister(thumbnail);
        }
    }
}
