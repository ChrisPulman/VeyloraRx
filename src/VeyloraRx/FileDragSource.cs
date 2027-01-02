// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices.Marshalling;

namespace VeyloraRx;

/// <summary>Owns one mouse-button offer. Cancellation stays latched across a Reveal reset.</summary>
/// <param name="reveal">Borrowed recovery event for the lifetime of the shell.</param>
/// <param name="right">Whether the right mouse button initiated the offer.</param>
[GeneratedComClass]
internal sealed partial class FileDragSource(EventWaitHandle? reveal, bool right = false) : IDropSource
{
    /// <summary>Set on the drag STA, including reentrant session and recovery messages.</summary>
    private bool _cancelled;

    /// <summary>Gets a value indicating whether the destination may choose between copy and link.</summary>
    internal bool RightButton { get; } = right;

    /// <inheritdoc/>
    public int QueryContinueDrag(int escape, uint keys)
    {
        const int Cancelled = 0x40101;
        const int Dropped = 0x40100;
        const uint LeftButton = 1;
        const uint RightMask = 2;
        var button = RightButton ? RightMask : LeftButton;
        if (_cancelled || escape != 0 || (keys & (button ^ (LeftButton | RightMask))) != 0 || reveal?.WaitOne(0) == true)
        {
            _cancelled = true;
            return Cancelled;
        }

        return (keys & button) == 0 ? Dropped : 0;
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int GiveFeedback(uint effect) => 0x40102;

    /// <summary>Prevents a subsequent button release from authorizing a drop.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Cancel() => _cancelled = true;
}
