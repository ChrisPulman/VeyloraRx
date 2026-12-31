// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;
using VeyloraRx.Ntfs;

namespace VeyloraRx.Ntfs.Tests;

/// <summary>Tests MFT continuation and journal overlap without requiring administrator permissions.</summary>
public sealed class NtfsFeedTests
{
    /// <summary>Baseline watermark.</summary>
    private const long Start = 10;

    /// <summary>Second watermark.</summary>
    private const long End = 20;

    /// <summary>Checks the baseline, intervening writes and replay cursor.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task CaptureAndReplay()
    {
        const int Operations = 2;
        const int HeaderBytes = 32;
        const int Stride = 5;
        var phase = 0;
        int Read(uint code, ReadOnlySpan<byte> input, Span<byte> output)
        {
            var request = MemoryMarshal.Cast<byte, long>(input);
            var result = MemoryMarshal.Cast<byte, long>(output);
            if (code == 0x900F4)
            {
                output.Clear();
                result[0] = 1;
                result[1] = 0;
                result[2] = phase == 0 ? Start : End;
                return HeaderBytes;
            }

            if (code == 0x900B3)
            {
                phase++;
                result[0] = 1;
                return request[0] == 0 ? sizeof(long) : 0;
            }

            result[0] = request[0] + Stride;
            return sizeof(long);
        }

        var feed = new NtfsFeed(Read);
        await Assert.That(feed.Checkpoint(CancellationToken.None)).IsEqualTo((1L, Start));
        var cursor = feed.Capture(static (_, _, _, _, _, _) => { }, CancellationToken.None);
        await Assert.That(cursor).IsEqualTo((1L, End));
        await Assert.That(feed.Replay(cursor, static (_, _, _, _, _, _) => { }, CancellationToken.None)).IsEqualTo(cursor);
        await Assert.That(phase).IsEqualTo(Operations);
    }

    /// <summary>Rejects resets, wraps, future cursors, short headers and nonprogressing reads.</summary>
    /// <param name="id">Saved identity.</param>
    /// <param name="position">Persisted next USN.</param>
    /// <param name="length">Returned native byte count.</param>
    /// <param name="lowest">Lowest valid position after a journal reset.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(1, 12, 32, 15)]
    [Arguments(1, 12, 32, 21)]
    [Arguments(1, 12, 32, -1)]
    [Arguments(1, 12, 24, 0)]
    [Arguments(0, 10, 32, 0)]
    [Arguments(1, 9, 32, 0)]
    [Arguments(1, 21, 32, 0)]
    [Arguments(1, 10, 0, 0)]
    [Arguments(1, 10, 32, 0)]
    public async Task RejectsInvalidJournal(int id, int position, int length, int lowest)
    {
        int Read(uint code, ReadOnlySpan<byte> _, Span<byte> output)
        {
            var result = MemoryMarshal.Cast<byte, long>(output);
            result[0] = 1;
            const int LowestIndex = 3;
            result[LowestIndex] = lowest;
            result[1] = lowest < 0 ? lowest : Start;
            result[2] = End;
            return code == 0x900F4 ? length : sizeof(long);
        }

        var feed = new NtfsFeed(Read);
        await Assert.That(() => feed.Replay((id, position), static (_, _, _, _, _, _) => { }, CancellationToken.None)).Throws<InvalidDataException>();
    }
}
