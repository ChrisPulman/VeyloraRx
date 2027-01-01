// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using static VeyloraRx.Ntfs.Tests.NtfsTableSource;

namespace VeyloraRx.Ntfs.Tests;

/// <summary>Interrupts journal reads without granting access to a partially applied table.</summary>
public sealed partial class NtfsIndexTests
{
    /// <summary>Exercises cancellation after a complete old-name block and before the new name arrives.</summary>
    /// <param name="mode">Change applied to the journal before resuming.</param>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    [Arguments("valid")]
    [Arguments("reset")]
    [Arguments("wrap")]
    [Arguments("link")]
    [Arguments("rewind")]
    public async Task ResumeAfterRead(string mode)
    {
        const int Two = 2;
        using var stop = new CancellationTokenSource();
        var source = new InterruptedSource(stop, mode == "link");
        var index = new NtfsIndex(new(source.Read), Root);
        _ = index.RefreshForPublication(CancellationToken.None);
        source.End = Start + Two;
        await Assert.That(() => index.RefreshForPublication(stop.Token)).Throws<OperationCanceledException>();
        await Assert.That(() => Names(index)).Throws<InvalidOperationException>();
        await Assert.That(source.Requests.Count).IsEqualTo(Two);
        await Assert.That(source.Requests[0]).IsEqualTo(Start);
        await Assert.That(source.Requests[1]).IsEqualTo(Start + 1);
        source.Change(mode);
        var result = index.RefreshForPublication(CancellationToken.None);
        await Assert.That(result.Next).IsEqualTo(source.End);
        var names = Names(index);
        await Assert.That(names.Count).IsEqualTo(1);
        var resumed = mode == "valid";
        await Assert.That(source.Scans).IsEqualTo(resumed ? 1 : Two);
        await Assert.That(names[0]).IsEqualTo(resumed ? @"\renamed" : @"\rebuilt");
        if (resumed)
        {
            await Assert.That(source.Requests[Two]).IsEqualTo(Start + 1);
        }
    }

    /// <summary>Cancellation from inside a visitor must leave no usable block boundary.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task InterruptedBlock()
    {
        const int Two = 2;
        using var stop = new CancellationTokenSource();
        var source = new NtfsTableSource { End = Start + Two };
        source.Changes.Add(Record(FileId, Root, Inside, Start));
        source.Changes.Add(Record(Parent, Root, Inside, Start + 1));
        ((long JournalId, long Next) Start, long Next)? paused = null;
        var feed = source.Feed;
        await Assert.That(() => feed.TryReplay((source.Id, Start), (_, _, _, _, _, _) => stop.Cancel(), stop.Token, ref paused)).Throws<OperationCanceledException>();
        await Assert.That(paused).IsNull();
    }

    /// <summary>Withholds a generation cancelled inside the last position query and resumes without replaying completed work.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task InterruptedCheckpointResumesCompleteBlock()
    {
        using var stop = new CancellationTokenSource();
        var source = new NtfsTableSource();
        source.Files.Add(Record(FileId, Root, Inside));
        var index = new NtfsIndex(source.Feed, Root);
        var token = CancellationToken.None;
        var previous = index.RefreshForPublication(token);
        source.Changes.Add(Record(FileId, Root, "updated", previous.Next, Moved));
        source.End++;
        var blocks = 0;
        source.AfterBlock = () =>
        {
            blocks++;
            source.DuringQuery = stop.Cancel;
        };

        await Assert.That(() => index.RefreshForPublication(stop.Token)).Throws<OperationCanceledException>();
        await Assert.That(() => Names(index)).Throws<InvalidOperationException>();
        source.DuringQuery = null;
        var result = index.RefreshForPublication(token);
        await Assert.That(result.Next).IsEqualTo(source.End);
        await Assert.That(source.Scans).IsEqualTo(1);
        await Assert.That(blocks).IsEqualTo(1);
        await Assert.That(Names(index)[0]).IsEqualTo(@"\updated");
    }

    /// <summary>Two independent journal blocks and a distinguishable replacement baseline.</summary>
    /// <param name="stop">Cancellation at the second native read.</param>
    /// <param name="link">Whether the first block invalidates alias metadata.</param>
    private sealed class InterruptedSource(CancellationTokenSource stop, bool link)
    {
        /// <summary>Current journal incarnation.</summary>
        private long _id = 1;

        /// <summary>Oldest readable USN.</summary>
        private long _first;

        /// <summary>Gets or sets the visible journal watermark.</summary>
        internal long End { get; set; } = Start;

        /// <summary>Gets the baseline count.</summary>
        internal int Scans { get; private set; }

        /// <summary>Gets native journal requests in order.</summary>
        internal List<long> Requests { get; } = [];

        /// <summary>Changes the journal while the publisher is idle.</summary>
        /// <param name="mode">Requested discontinuity.</param>
        internal void Change(string mode)
        {
            if (mode == "wrap")
            {
                _first = Start + 1;
            }
            else if (mode == "reset")
            {
                _id++;
            }
            else if (mode == "rewind")
            {
                End = Start;
            }
        }

        /// <summary>Returns a single native block per call.</summary>
        /// <param name="control">Operation identifier.</param>
        /// <param name="input">Native request.</param>
        /// <param name="output">Borrowed response storage.</param>
        /// <returns>Response size.</returns>
        internal int Read(uint control, ReadOnlySpan<byte> input, Span<byte> output)
        {
            const uint Query = 0x900F4;
            const uint Mft = 0x900B3;
            const uint Link = 0x10000;
            const int Header = 32;
            const int Watermark = 16;
            if (control == Query)
            {
                output[..Header].Clear();
                BinaryPrimitives.WriteInt64LittleEndian(output, _id);
                BinaryPrimitives.WriteInt64LittleEndian(output[sizeof(long)..], _first);
                BinaryPrimitives.WriteInt64LittleEndian(output[Watermark..], End);
                return Header;
            }

            var cursor = BinaryPrimitives.ReadInt64LittleEndian(input);
            byte[] record;
            if (control == Mft)
            {
                if (cursor != 0)
                {
                    return 0;
                }

                Scans++;
                record = Record(FileId, Root, Scans == 1 ? Inside : "rebuilt");
            }
            else
            {
                Requests.Add(cursor);
                if (cursor != Start)
                {
                    stop.Cancel();
                }

                record = cursor == Start ? Record(FileId, Root, Inside, cursor, link ? Link : Old) : Record(FileId, Root, "renamed", cursor, Moved);
            }

            BinaryPrimitives.WriteInt64LittleEndian(output, cursor + 1);
            record.CopyTo(output[sizeof(long)..]);
            return sizeof(long) + record.Length;
        }
    }
}
