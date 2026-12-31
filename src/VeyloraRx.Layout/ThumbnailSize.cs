// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace VeyloraRx.Layout;

/// <summary>Native source dimensions.</summary>
[StructLayout(LayoutKind.Sequential)]
internal readonly record struct ThumbnailSize
{
    /// <summary>Gets source width.</summary>
    internal int Width { get; init; }

    /// <summary>Gets source height.</summary>
    internal int Height { get; init; }
}
