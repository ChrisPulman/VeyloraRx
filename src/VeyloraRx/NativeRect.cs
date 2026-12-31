// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace VeyloraRx;

/// <summary>Physical pixel rectangle.</summary>
[StructLayout(LayoutKind.Sequential)]
internal record struct NativeRect
{
    /// <summary>Gets or sets the native Left field.</summary>
    internal int Left { get; set; }

    /// <summary>Gets or sets the native Top field.</summary>
    internal int Top { get; set; }

    /// <summary>Gets or sets the native Right field.</summary>
    internal int Right { get; set; }

    /// <summary>Gets or sets the native Bottom field.</summary>
    internal int Bottom { get; set; }
}
