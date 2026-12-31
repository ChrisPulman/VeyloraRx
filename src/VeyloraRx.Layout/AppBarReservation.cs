// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Layout;

/// <summary>Owns a temporary shell reservation. Dispose before destroying its HWND; use only on its window thread.</summary>
[System.Diagnostics.DebuggerDisplay("{Bounds}")]
public sealed class AppBarReservation : IDisposable
{
    /// <summary>Stores platform state.</summary>
    private readonly IAppBarPlatform _platform;

    /// <summary>References the host-owned HWND without owning its lifetime.</summary>
    private readonly WindowReference _window;

    /// <summary>Stores callbackMessage state.</summary>
    private readonly uint _callbackMessage;

    /// <summary>Stores edge state.</summary>
    private AppBarEdge _edge;

    /// <summary>Stores thickness state.</summary>
    private int _thickness;

    /// <summary>Stores display state.</summary>
    private DisplayBounds _display;

    /// <summary>Stores disposed state.</summary>
    private int _disposed;

    /// <summary>Stores positioning state.</summary>
    private int _positioning;

    /// <summary>Initializes a new instance of the <see cref="AppBarReservation"/> class and reserves space.</summary>
    /// <param name="platform">Shell transport.</param>
    /// <param name="window">Host HWND.</param>
    /// <param name="callbackMessage">Host message used for appbar callbacks.</param>
    /// <param name="edge">Dock edge.</param>
    /// <param name="thicknessPixels">DPI-scaled physical thickness.</param>
    /// <param name="display">Physical monitor bounds.</param>
    public AppBarReservation(IAppBarPlatform platform, nint window, uint callbackMessage, AppBarEdge edge, int thicknessPixels, DisplayBounds display)
    {
        ArgumentNullException.ThrowIfNull(platform);
        ArgumentOutOfRangeException.ThrowIfZero(window);
        ArgumentOutOfRangeException.ThrowIfLessThan(callbackMessage, 0x400U);
        Validate(edge, thicknessPixels, display);
        _platform = platform;
        _window = new(window);
        _callbackMessage = callbackMessage;
        _edge = edge;
        _thickness = thicknessPixels;
        _display = display;
        _platform.Register(window, callbackMessage);
        try
        {
            _ = Position();
        }
        catch
        {
            _platform.Remove(window);
            throw;
        }
    }

    /// <summary>Gets the latest negotiated physical rectangle.</summary>
    public DisplayBounds Bounds { get; private set; }

    /// <summary>Updates geometry after display, settings, or DPI changes.</summary>
    /// <param name="edge">Dock edge.</param>
    /// <param name="thicknessPixels">Physical thickness.</param>
    /// <param name="display">Monitor bounds.</param>
    public void Update(AppBarEdge edge, int thicknessPixels, DisplayBounds display)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        Validate(edge, thicknessPixels, display);
        _edge = edge;
        _thickness = thicknessPixels;
        _display = display;
        _ = Position();
    }

    /// <summary>Routes ABN_POSCHANGED from the host window procedure.</summary>
    /// <param name="message">Window message.</param>
    /// <param name="notification">Notification identifier.</param>
    /// <returns>Whether this notification applied a new position.</returns>
    public bool HandleMessage(uint message, nuint notification)
    {
        if (Volatile.Read(ref _disposed) != 0 || message != _callbackMessage || notification != 1)
        {
            return false;
        }

        return Position();
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _platform.Remove(_window.Value);
    }

    /// <summary>Validates physical geometry.</summary>
    /// <param name="edge">Dock edge.</param>
    /// <param name="thickness">Physical thickness.</param>
    /// <param name="display">Monitor rectangle.</param>
    private static void Validate(AppBarEdge edge, int thickness, DisplayBounds display)
    {
        ArgumentOutOfRangeException.ThrowIfNegative((int)edge);
        ArgumentOutOfRangeException.ThrowIfGreaterThan((int)edge, (int)AppBarEdge.Bottom);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(thickness);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(display.Right, display.Left);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(display.Bottom, display.Top);
        var available = edge is AppBarEdge.Left or AppBarEdge.Right ? (long)display.Right - display.Left : (long)display.Bottom - display.Top;
        ArgumentOutOfRangeException.ThrowIfGreaterThan(thickness, available);
    }

    /// <summary>Negotiates and applies geometry, ignoring nested callbacks.</summary>
    /// <returns>Whether this invocation applied a new position.</returns>
    /// <exception cref="InvalidOperationException">The shell returned an area outside the selected display.</exception>
    private bool Position()
    {
        if (Interlocked.Exchange(ref _positioning, 1) != 0)
        {
            return false;
        }

        try
        {
            var request = _edge switch
            {
                AppBarEdge.Left => _display with { Right = _display.Left + _thickness },
                AppBarEdge.Top => _display with { Bottom = _display.Top + _thickness },
                AppBarEdge.Right => _display with { Left = _display.Right - _thickness },
                _ => _display with { Top = _display.Bottom - _thickness },
            };
            var granted = _platform.Reserve(_window.Value, _edge, request);
            if (Volatile.Read(ref _disposed) != 0)
            {
                return false;
            }

            Validate(_edge, _thickness, granted);
            if (granted.Left < _display.Left || granted.Right > _display.Right || granted.Top < _display.Top || granted.Bottom > _display.Bottom)
            {
                throw new InvalidOperationException("The appbar reservation lies outside its monitor.");
            }

            _platform.Move(_window.Value, granted);
            Bounds = granted;
            return true;
        }
        finally
        {
            Volatile.Write(ref _positioning, 0);
        }
    }

    /// <summary>A borrowed host window reference; destroying the HWND is the host's responsibility.</summary>
    [System.Diagnostics.DebuggerDisplay("{Value}")]
    private readonly struct WindowReference
    {
        /// <summary>Initializes a new instance of the <see cref="WindowReference"/> struct.</summary>
        /// <param name="value">The borrowed HWND.</param>
        internal WindowReference(nint value) => Value = value;

        /// <summary>Gets the borrowed HWND.</summary>
        internal nint Value { get; }
    }
}
