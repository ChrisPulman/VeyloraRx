// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;
using VeyloraRx.Ntfs;

namespace VeyloraRx.Ntfs.Tests;

/// <summary>Rejects impossible native output lengths without consuming borrowed data.</summary>
public sealed class NtfsReadBoundsTests
{
    /// <summary>Rejects malformed journal headers and accepts the next valid request.</summary>
    /// <param name="length">Invalid native byte count.</param>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    [Arguments(-1)]
    [Arguments(129)]
    public async Task HeaderLengthCanRecover(int length)
    {
        const int HeaderBytes = 32;
        const int Watermark = 2;
        const long Next = 10;
        var malformed = true;
        int Read(uint _, ReadOnlySpan<byte> input, Span<byte> output)
        {
            if (!input.IsEmpty)
            {
                throw new InvalidOperationException("Expected a journal query without input.");
            }

            var fields = MemoryMarshal.Cast<byte, long>(output);
            fields.Clear();
            fields[0] = 1;
            fields[Watermark] = Next;
            return malformed ? length : HeaderBytes;
        }

        var feed = new NtfsFeed(Read);
        await Assert.That(() => feed.Checkpoint(CancellationToken.None)).Throws<InvalidDataException>();
        malformed = false;
        await Assert.That(feed.Checkpoint(CancellationToken.None)).IsEqualTo((1L, Next));
    }

    /// <summary>Rejects invalid MFT and journal block lengths before visiting records.</summary>
    /// <param name="journal">Read the journal instead of the baseline.</param>
    /// <param name="length">Invalid native byte count.</param>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    [Arguments(false, -1)]
    [Arguments(false, 65_537)]
    [Arguments(true, -1)]
    [Arguments(true, 65_537)]
    public async Task BlockLengthCanRecover(bool journal, int length)
    {
        const uint Query = 0x900F4;
        const int HeaderBytes = 32;
        const int Watermark = 2;
        const long Next = 10;
        const long Previous = 9;
        var malformed = true;
        var visits = 0;
        int Read(uint code, ReadOnlySpan<byte> _, Span<byte> output)
        {
            var fields = MemoryMarshal.Cast<byte, long>(output);
            fields.Clear();
            if (code == Query)
            {
                fields[0] = 1;
                fields[Watermark] = Next;
                return HeaderBytes;
            }

            fields[0] = Next;
            if (malformed)
            {
                return length;
            }

            return journal ? sizeof(long) : 0;
        }

        Action<ulong, ulong, long, uint, FileAttributes, ReadOnlySpan<char>> visit = (_, _, _, _, _, _) => visits++;
        var feed = new NtfsFeed(Read);
        void Run()
        {
            if (journal)
            {
                _ = feed.Replay((1, Previous), visit, CancellationToken.None);
            }
            else
            {
                _ = feed.Capture(visit, CancellationToken.None);
            }
        }

        await Assert.That(Run).Throws<InvalidDataException>();
        await Assert.That(visits).IsZero();
        malformed = false;
        Run();
        await Assert.That(visits).IsZero();
    }
}
