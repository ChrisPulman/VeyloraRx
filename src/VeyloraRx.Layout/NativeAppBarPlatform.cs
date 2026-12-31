// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.ComponentModel;
using System.Runtime.InteropServices;

namespace VeyloraRx.Layout;

/// <summary>Native AOT-compatible appbar transport; never changes persistent shell settings.</summary>
[System.Diagnostics.DebuggerDisplay("Native appbar platform")]
public sealed class NativeAppBarPlatform : IAppBarPlatform
{
    /// <summary>Stores message state.</summary>
    private const uint QueryPosition = 2;

    /// <summary>Sets the shell reservation.</summary>
    private const uint SetPosition = 3;

    /// <summary>Sends native appbar messages.</summary>
    private readonly Func<uint, nint, nuint> _message;

    /// <summary>Stores move state.</summary>
    private readonly Func<nint, int, int, int, int, bool> _move;

    /// <summary>Stores metric state.</summary>
    private readonly Func<int, int> _metric;

    /// <summary>Initializes a new instance of the <see cref="NativeAppBarPlatform"/> class.</summary>
    public NativeAppBarPlatform()
        : this(null, null, null)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="NativeAppBarPlatform"/> class.</summary>
    /// <param name="message">Optional synchronous SHAppBarMessage transport. The pointer refers to APPBARDATA.</param>
    /// <param name="move">Optional synchronous window positioning transport.</param>
    /// <param name="metric">Optional GetSystemMetrics transport.</param>
    public NativeAppBarPlatform(Func<uint, nint, nuint>? message, Func<nint, int, int, int, int, bool>? move, Func<int, int>? metric)
    {
        _message = message ?? NativeMethods.SendMessage;
        _move = move ?? MoveWindow;
        _metric = metric ?? NativeMethods.GetSystemMetrics;
    }

    /// <summary>Gets primary monitor bounds in physical pixels when called by a per-monitor DPI-aware host.</summary>
    public DisplayBounds PrimaryDisplay => new(0, 0, _metric(0), _metric(1));

    /// <inheritdoc/>
    public unsafe void Register(nint window, uint callbackMessage)
    {
        var data = CreateData(window);
        data.Callback = callbackMessage;
        if (_message(0, (nint)(&data)) == 0)
        {
            throw new InvalidOperationException("The shell refused the appbar registration.");
        }
    }

    /// <inheritdoc/>
    public unsafe DisplayBounds Reserve(nint window, AppBarEdge edge, DisplayBounds bounds)
    {
        var data = CreateData(window);
        data.Edge = (uint)edge;
        data.Left = bounds.Left;
        data.Top = bounds.Top;
        data.Right = bounds.Right;
        data.Bottom = bounds.Bottom;
        _ = _message(QueryPosition, (nint)(&data));
        switch (edge)
        {
            case AppBarEdge.Left:
            {
                data.Right = data.Left + (bounds.Right - bounds.Left);
                break;
            }

            case AppBarEdge.Top:
            {
                data.Bottom = data.Top + (bounds.Bottom - bounds.Top);
                break;
            }

            case AppBarEdge.Right:
            {
                data.Left = data.Right - (bounds.Right - bounds.Left);
                break;
            }

            default:
            {
                data.Top = data.Bottom - (bounds.Bottom - bounds.Top);
                break;
            }
        }

        _ = _message(SetPosition, (nint)(&data));
        return new(data.Left, data.Top, data.Right, data.Bottom);
    }

    /// <inheritdoc/>
    public void Move(nint window, DisplayBounds bounds)
    {
        if (!_move(window, bounds.Left, bounds.Top, bounds.Right - bounds.Left, bounds.Bottom - bounds.Top))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }
    }

    /// <inheritdoc/>
    public unsafe void Remove(nint window)
    {
        var data = CreateData(window);
        _ = _message(1, (nint)(&data));
    }

    /// <summary>Creates the native ABI payload.</summary>
    /// <param name="window">Host window.</param>
    /// <returns>Initialized payload.</returns>
    private static unsafe AppBarData CreateData(nint window) => new() { Size = (uint)sizeof(AppBarData), Window = window, Parameter = 0 };

    /// <summary>Positions without activation or z-order changes.</summary>
    /// <param name="window">Window.</param>
    /// <param name="left">Left.</param>
    /// <param name="top">Top.</param>
    /// <param name="width">Width.</param>
    /// <param name="height">Height.</param>
    /// <returns>Whether positioning succeeded.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool MoveWindow(nint window, int left, int top, int width, int height) => NativeMethods.SetWindowPos(window, 0, left, top, width, height, 0x14) != 0;

    /// <summary>APPBARDATA ABI payload.</summary>
    [System.Diagnostics.DebuggerDisplay("{Left},{Top},{Right},{Bottom}")]
    [StructLayout(LayoutKind.Sequential)]
    private struct AppBarData
    {
        /// <summary>Gets or sets native Size.</summary>
        internal uint Size { get; set; }

        /// <summary>Gets or sets native Window.</summary>
        internal nint Window { get; set; }

        /// <summary>Gets or sets native Callback.</summary>
        internal uint Callback { get; set; }

        /// <summary>Gets or sets native Edge.</summary>
        internal uint Edge { get; set; }

        /// <summary>Gets or sets native Left.</summary>
        internal int Left { get; set; }

        /// <summary>Gets or sets native Top.</summary>
        internal int Top { get; set; }

        /// <summary>Gets or sets native Right.</summary>
        internal int Right { get; set; }

        /// <summary>Gets or sets native Bottom.</summary>
        internal int Bottom { get; set; }

        /// <summary>Gets or sets native Parameter.</summary>
        internal nint Parameter { get; set; }
    }
}
