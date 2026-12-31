// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace VeyloraRx;

/// <summary>Message pump record matching MSG.</summary>
[StructLayout(LayoutKind.Sequential)]
internal readonly record struct NativeMessage
{
    /// <summary>Gets the native Window field.</summary>
    internal nint Window { get; init; }

    /// <summary>Gets the native Message field.</summary>
    internal uint Message { get; init; }

    /// <summary>Gets the native Word field.</summary>
    internal nuint Word { get; init; }

    /// <summary>Gets the native Data field.</summary>
    internal nint Data { get; init; }

    /// <summary>Gets the native Time field.</summary>
    internal uint Time { get; init; }

    /// <summary>Gets the native X field.</summary>
    internal int X { get; init; }

    /// <summary>Gets the native Y field.</summary>
    internal int Y { get; init; }

    /// <summary>Gets the native Private field.</summary>
    internal uint Private { get; init; }
}
