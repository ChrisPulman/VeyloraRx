// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static VeyloraRx.NativeMethods;

namespace VeyloraRx;

/// <summary>Centers copied native icons in device pixels without allocating a bitmap.</summary>
internal sealed partial class Palette
{
    /// <summary>Draws an HICON with its native alpha channel, preserving the glyph fallback.</summary>
    /// <param name="dc">The destination context.</param>
    /// <param name="icon">The handle borrowed for this paint.</param>
    /// <param name="bounds">The available rectangle.</param>
    /// <param name="logicalSize">Preferred size at 96 DPI.</param>
    /// <returns>Whether the provider image was drawn.</returns>
    private bool DrawApplication(nint dc, Windows.ApplicationIcon? icon, NativeRect bounds, int logicalSize)
    {
        if (icon is null)
        {
            return false;
        }

        const int Normal = 3;
        var size = Math.Min(Scale(logicalSize), Math.Min(bounds.Right - bounds.Left, bounds.Bottom - bounds.Top));
        var x = bounds.Left + ((bounds.Right - bounds.Left - size) / Half);
        var y = bounds.Top + ((bounds.Bottom - bounds.Top - size) / Half);
        return DrawApplicationIcon(dc, x, y, icon, size, size, 0, 0, Normal) != 0;
    }

    /// <summary>Leaves room for the icon on a populated dock button.</summary>
    /// <param name="dc">The destination context.</param>
    /// <param name="icon">The cached image, if available.</param>
    /// <param name="bounds">The initial caption bounds.</param>
    /// <returns>The remaining text area.</returns>
    private NativeRect WithIcon(nint dc, Windows.ApplicationIcon? icon, NativeRect bounds)
    {
        var image = bounds with { Left = bounds.Left + Scale(Padding), Right = bounds.Left + Scale(Padding + InlineIcon) };
        if (DrawApplication(dc, icon, image, InlineIcon))
        {
            bounds.Left = image.Right + Scale(Padding);
        }

        return bounds;
    }
}
