// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;
using VeyloraRx.Ntfs;

namespace VeyloraRx.Ntfs.Tests;

/// <summary>Checks bounded reason-only reads without touching a volume.</summary>
public sealed class NtfsChangeTests
{
    /// <summary>First record available in the simulated journal.</summary>
    private const long First = 10;

    /// <summary>End of the two-block test window.</summary>
    private const long End = 12;

    /// <summary>Checks flags, ledger continuity and strict bounds for unnamed records.</summary>
    /// <param name="reason">USN reason mask.</param>
    /// <param name="attributes">DOS attributes.</param>
    /// <param name="expected">Expected provisional reuse.</param>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    [Arguments(1U, 0, true)]
    [Arguments(0x80000006U, 32, true)]
    [Arguments(0U, 0, false)]
    [Arguments(0x80000000U, 0, false)]
    [Arguments(0x101U, 0, false)]
    [Arguments(0x201U, 0, false)]
    [Arguments(0x801U, 0, false)]
    [Arguments(0x1001U, 0, false)]
    [Arguments(0x8001U, 0, false)]
    [Arguments(0x10001U, 0, false)]
    [Arguments(1U, 16, false)]
    [Arguments(1U, 1024, false)]
    [Arguments(1U, 4096, false)]
    public async Task RestrictsChanges(uint reason, int attributes, bool expected)
    {
        var reader = Feed(reason, attributes, End);
        await Assert.That(reader.HasOnlyDataChanges((1, First), End, CancellationToken.None)).IsEqualTo(expected);
    }

    /// <summary>Rejects stale requests, changing watermarks, malformed blocks and excessive work.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task BoundsChanges()
    {
        const int Blocks = 16;
        const int Oversize = 65_537;
        const int HeaderOnly = 8;
        var token = CancellationToken.None;
        var cursor = (1L, First);
        var reader = Feed(1, 0, End);
        await Assert.That(reader.HasOnlyDataChanges((0, First), End, token)).IsFalse();
        await Assert.That(reader.HasOnlyDataChanges((1, First - 1), End, token)).IsFalse();
        await Assert.That(reader.HasOnlyDataChanges((1, End), End, token)).IsFalse();
        await Assert.That(reader.HasOnlyDataChanges(cursor, End + 1, token)).IsFalse();
        await Assert.That(Feed(1, 0, End, HeaderOnly).HasOnlyDataChanges(cursor, End, token)).IsFalse();
        await Assert.That(Feed(1, 0, End, Oversize).HasOnlyDataChanges(cursor, End, token)).IsFalse();
        await Assert.That(Feed(1, 0, End, shift: -1).HasOnlyDataChanges(cursor, End, token)).IsFalse();
        await Assert.That(Feed(1, 0, End, shift: 1).HasOnlyDataChanges(cursor, End, token)).IsFalse();
        await Assert.That(Feed(1, 0, End, step: End).HasOnlyDataChanges(cursor, End, token)).IsFalse();
        await Assert.That(Feed(1, 0, End, reset: true).HasOnlyDataChanges(cursor, End, token)).IsFalse();
        const long Beyond = First + Blocks + 1;
        await Assert.That(Feed(1, 0, Beyond).HasOnlyDataChanges(cursor, Beyond, token)).IsFalse();
    }

    /// <summary>Produces one redacted v2 record per request.</summary>
    /// <param name="reason">Change flags.</param>
    /// <param name="attributes">File attributes.</param>
    /// <param name="end">Volume watermark.</param>
    /// <param name="bytes">Override response length.</param>
    /// <param name="shift">Shift record USN.</param>
    /// <param name="step">Cursor advance.</param>
    /// <param name="reset">Simulate journal replacement during replay.</param>
    /// <returns>Reader over controlled buffers.</returns>
    private static NtfsFeed Feed(uint reason, int attributes, long end, int bytes = 0, long shift = 0, long step = 1, bool reset = false)
    {
        const int HeaderBytes = 32;
        const int RecordBytes = 64;
        const int Watermark = 2;
        const int Version = 2;
        const int VersionShift = 32;
        const int Sequence = 4;
        const int Reason = 12;
        const int Attributes = 15;
        var sampled = false;
        return new(Read);

        int Read(uint code, ReadOnlySpan<byte> input, Span<byte> output)
        {
            output.Clear();
            var values = MemoryMarshal.Cast<byte, long>(output);
            if (code == 0x900F4)
            {
                values[0] = reset && sampled ? 0 : 1;
                values[1] = First;
                values[Watermark] = end;
                sampled = true;
                return HeaderBytes;
            }

            var request = MemoryMarshal.Cast<byte, long>(input);
            if (code != 0x903AB || request[1] != uint.MaxValue)
            {
                throw new InvalidOperationException("Expected all reasons on the unprivileged reader.");
            }

            values[0] = request[0] + step;
            values[1] = RecordBytes | ((long)Version << VersionShift);
            values[Sequence] = request[0] + shift;
            var words = MemoryMarshal.Cast<byte, uint>(output);
            words[Reason] = reason;
            words[Attributes] = (uint)attributes;
            return bytes == 0 ? sizeof(long) + RecordBytes : bytes;
        }
    }
}
