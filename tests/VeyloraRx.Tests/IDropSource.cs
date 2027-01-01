// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace VeyloraRx.Tests;

/// <summary>Windows drag source ABI used to force cancellation in a shell integration test.</summary>
[GeneratedComInterface]
[Guid("00000121-0000-0000-C000-000000000046")]
internal partial interface IDropSource
{
    /// <summary>Checks whether a drop is permitted.</summary>
    /// <param name="escape">Escape state.</param>
    /// <param name="keys">Button state.</param>
    /// <returns>Drag disposition.</returns>
    [PreserveSig]
    int QueryContinueDrag(int escape, uint keys);

    /// <summary>Responds to effects.</summary>
    /// <param name="effect">Current effect.</param>
    /// <returns>Feedback policy.</returns>
    [PreserveSig]
    int GiveFeedback(uint effect);
}
