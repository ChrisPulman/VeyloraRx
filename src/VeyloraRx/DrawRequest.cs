// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace VeyloraRx;

/// <summary>Owner draw notification matching DRAWITEMSTRUCT.</summary>
[StructLayout(LayoutKind.Sequential)]
internal readonly record struct DrawRequest
{
    /// <summary>Gets the native Type field.</summary>
    internal uint Type { get; init; }

    /// <summary>Gets the native Id field.</summary>
    internal uint Id { get; init; }

    /// <summary>Gets the native Index field.</summary>
    internal uint Index { get; init; }

    /// <summary>Gets the native Action field.</summary>
    internal uint Action { get; init; }

    /// <summary>Gets the native State field.</summary>
    internal uint State { get; init; }

    /// <summary>Gets the native Window field.</summary>
    internal nint Window { get; init; }

    /// <summary>Gets the native Context field.</summary>
    internal nint Context { get; init; }

    /// <summary>Gets the native Bounds field.</summary>
    internal NativeRect Bounds { get; init; }

    /// <summary>Gets the native Data field.</summary>
    internal nuint Data { get; init; }
}
