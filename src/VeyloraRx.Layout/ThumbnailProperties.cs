// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace VeyloraRx.Layout;

/// <summary>Native thumbnail properties.</summary>
[StructLayout(LayoutKind.Sequential)]
internal readonly record struct ThumbnailProperties
{
    /// <summary>Display property flags.</summary>
    internal const uint DisplayFlags = 29;

    /// <summary>Gets the native Flags value.</summary>
    internal uint Flags { get; init; }

    /// <summary>Gets the native Destination value.</summary>
    internal DisplayBounds Destination { get; init; }

    /// <summary>Gets the native Source value.</summary>
    internal DisplayBounds Source { get; init; }

    /// <summary>Gets the native Opacity value.</summary>
    internal byte Opacity { get; init; }

    /// <summary>Gets the native Visible value.</summary>
    internal int Visible { get; init; }

    /// <summary>Gets the native ClientOnly value.</summary>
    internal int ClientOnly { get; init; }
}
