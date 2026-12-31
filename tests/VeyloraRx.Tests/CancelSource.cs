// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices.Marshalling;

namespace VeyloraRx.Tests;

/// <summary>Unconditionally cancels the drag before a target can receive a drop.</summary>
[GeneratedComClass]
internal sealed partial class CancelSource : IDropSource
{
    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int QueryContinueDrag(int escape, uint keys) => 0x40101;

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int GiveFeedback(uint effect) => 0x40102;
}
