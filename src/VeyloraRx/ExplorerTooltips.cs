// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx;

/// <summary>Owns native hover descriptions that follow each control's accessible caption.</summary>
internal sealed class ExplorerTooltips : IDisposable
{
    /// <summary>Frame receiving tooltip notifications.</summary>
    private readonly nint _parent;

    /// <summary>Owned common control.</summary>
    private readonly OwnedWindow _owner;

    /// <summary>Initializes a new instance of the <see cref="ExplorerTooltips"/> class.</summary>
    /// <param name="parent">Browser frame.</param>
    internal ExplorerTooltips(nint parent)
    {
        InitCommonControls();
        _parent = parent;
        _owner = new(CreateWindowEx(0, "tooltips_class32", string.Empty, 0x80000003, 0, 0, 0, 0, parent, 0, GetModuleHandle(0), 0));
        _ = SendMessage(Window, 0x2005, 1, 0);
    }

    /// <summary>Gets the native tooltip control.</summary>
    internal nint Window => _owner.Window;

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _owner.Dispose();

    /// <summary>Registers one control for automatic native pointer tracking.</summary>
    /// <param name="control">Child whose caption describes its action.</param>
    internal unsafe void Add(nint control)
    {
        var tool = new Tool { Size = (uint)sizeof(Tool), Flags = 0x11, Parent = _parent, Id = (nuint)control, Bounds = default, Instance = 0, Text = -1, Parameter = 0 };
        _ = SendMessage(Window, 0x0432, 0, (nint)(&tool));
    }

    /// <summary>Supplies the current caption when Windows requests a hover description.</summary>
    /// <param name="notification">Borrowed NMTTDISPINFOW notification.</param>
    /// <returns>Whether this tooltip consumed the notification.</returns>
    internal unsafe bool Describe(nint notification)
    {
        var request = (Description*)notification;
        const uint GetDescription = unchecked((uint)-530);
        if (notification == 0 || request->Window != Window || request->Code != GetDescription)
        {
            return false;
        }

        var buffer = (char*)(request + 1);
        _ = GetWindowText((nint)request->Id, buffer, Description.Capacity);
        request->Text = (nint)buffer;
        return true;
    }

    /// <summary>TOOLINFOW through lParam for compatibility with both classic and themed common controls.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal readonly record struct Tool
    {
        /// <summary>Gets the native structure size.</summary>
        internal uint Size { get; init; }

        /// <summary>Gets handle identity and automatic subclass tracking.</summary>
        internal uint Flags { get; init; }

        /// <summary>Gets the notification receiver.</summary>
        internal nint Parent { get; init; }

        /// <summary>Gets the child window identity.</summary>
        internal nuint Id { get; init; }

        /// <summary>Gets the unused rectangle for handle-based tools.</summary>
        internal NativeRect Bounds { get; init; }

        /// <summary>Gets the optional resource module.</summary>
        internal nint Instance { get; init; }

        /// <summary>Gets the callback marker.</summary>
        internal nint Text { get; init; }

        /// <summary>Gets optional application data.</summary>
        internal nint Parameter { get; init; }
    }

    /// <summary>Native NMTTDISPINFOW layout with its inline caption buffer.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal record struct Description
    {
        /// <summary>Native inline text capacity, including its terminator.</summary>
        internal const int Capacity = 80;

        /// <summary>Gets or sets the sending tooltip.</summary>
        internal nint Window { get; set; }

        /// <summary>Gets the hovered child.</summary>
        internal nuint Id { get; init; }

        /// <summary>Gets or sets the notification identifier.</summary>
        internal uint Code { get; set; }

        /// <summary>Gets or sets the returned caption pointer.</summary>
        internal nint Text { get; set; }
    }
}
