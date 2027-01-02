// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Layout;

/// <summary>Owns one live DWM thumbnail. Serialize calls on a single presenter, independently of the destination's UI loop.</summary>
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
    public bool Show(nint destination, nint source, DisplayBounds bounds) => Present(destination, source, bounds, false) != default;

    /// <summary>Fits a thumbnail at the origin of a hidden, independently positioned popup.</summary>
    /// <param name="destination">Owned top-level popup in this process.</param>
    /// <param name="source">Source HWND.</param>
    /// <param name="bounds">Available space in the parent panel.</param>
    /// <returns>Popup placement within the panel, or an empty rectangle on failure.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public DisplayBounds ShowOverlay(nint destination, nint source, DisplayBounds bounds) => Present(destination, source, bounds, true);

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

    /// <summary>Computes the fitted rectangle and positions the image in the destination.</summary>
    /// <param name="destination">Destination HWND.</param>
    /// <param name="source">Source HWND.</param>
    /// <param name="bounds">Card bounds.</param>
    /// <param name="overlay">Whether the popup itself provides the centering offset.</param>
    /// <returns>Fitted bounds or an empty rectangle.</returns>
    private DisplayBounds Present(nint destination, nint source, DisplayBounds bounds, bool overlay)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var width = (long)bounds.Right - bounds.Left;
            var height = (long)bounds.Bottom - bounds.Top;
            if (!IsValid(destination, source, width, height))
            {
                HideCore();
                return default;
            }

            if (!EnsureRegistration(destination, source))
            {
                return default;
            }

            if (_native.QuerySize(_thumbnail, out var size) < 0 || size.Width <= 0 || size.Height <= 0)
            {
                HideCore();
                return default;
            }

            var scale = Math.Min(1D, Math.Min((double)width / size.Width, (double)height / size.Height));
            var fittedWidth = Math.Max(1, (int)(size.Width * scale));
            var fittedHeight = Math.Max(1, (int)(size.Height * scale));
            var left = (int)(bounds.Left + ((width - fittedWidth) / CenterDivisor));
            var top = (int)(bounds.Top + ((height - fittedHeight) / CenterDivisor));
            var fitted = new DisplayBounds(left, top, left + fittedWidth, top + fittedHeight);
            var target = overlay ? new DisplayBounds(0, 0, fittedWidth, fittedHeight) : fitted;
            return Apply(target) ? fitted : default;
        }
    }

    /// <summary>Reuses a matching registration or obtains a new one for this source.</summary>
    /// <param name="destination">Owned destination HWND.</param>
    /// <param name="source">Source HWND.</param>
    /// <returns>Whether the registration can be used.</returns>
    private bool EnsureRegistration(nint destination, nint source)
    {
        if (_destination == destination && _source == source)
        {
            return true;
        }

        HideCore();
        var result = _native.Register(destination, source, out _thumbnail);
        if (result < 0 || _thumbnail == 0)
        {
            HideCore();
            return false;
        }

        _destination = destination;
        _source = source;
        return true;
    }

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
