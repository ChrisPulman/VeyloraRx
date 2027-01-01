// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.ComponentModel;
using VeyloraRx.Ntfs;
using VeyloraRx.Search;

namespace VeyloraRx.Ntfs.Tests;

/// <summary>Checks recovery before publication and persistence.</summary>
public sealed partial class NtfsLinkTests
{
    /// <summary>Interrupt the fresh-name half of a rename.</summary>
    private const string CancelReplay = "cancel";

    /// <summary>Recovers a warm volume without requiring another client request.</summary>
    /// <param name="mode">Change between requests.</param>
    /// <param name="scans">Expected total baseline count.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("trimmed", 2)]
    [Arguments("wrap", 2)]
    [Arguments("reset", 2)]
    [Arguments("link", 2)]
    [Arguments("split", 1)]
    [Arguments(CancelReplay, 1)]
    [Arguments("pending", 2)]
    public async Task RecoversBeforePublication(string mode, int scans)
    {
        const int Prefix = 2;
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var token = CancellationToken.None;
            var drive = folder.FullName[0];
            var root = NtfsAccess.ResolveDirectory(drive, @"\").GetValueOrDefault();
            var source = new NtfsTableSource();
            var file = Path.Join(folder.FullName, "before.txt");
            var last = Path.Join(folder.FullName, "after.txt");
            await File.WriteAllTextAsync(file, "text");
            var nested = folder.CreateSubdirectory("empty");
            Populate(source, nested, root.Reference, false, file);
            var parent = NtfsAccess.ResolveDirectory(drive, folder.FullName[Prefix..] + @"\").GetValueOrDefault();
            var identity = NtfsAccess.Resolve(drive, file.AsSpan(Prefix)).GetValueOrDefault();
            var publisher = new NtfsPublisher(drive, root.Serial, root.Reference, source.Feed, static names => DrivePage.Create(names).Data);
            var initial = publisher.Build(drive, token);
            await VerifyCacheAsync(folder, initial!, file, token);
            await Assert.That(() => publisher.Build(drive, new(true))).Throws<OperationCanceledException>();
            File.Move(file, last);
            source.Files.Clear();
            Populate(source, nested, root.Reference, false, last);
            using var stop = new CancellationTokenSource();
            Interrupt(source, mode, identity.Reference, parent.Reference, stop);
            if (mode == CancelReplay)
            {
                await Assert.That(() => publisher.Build(drive, stop.Token)).Throws<OperationCanceledException>();
                await VerifyReopenedAsync(folder, initial!, file, token);
            }

            var image = publisher.Build(drive, token)!;
            await Assert.That(source.Scans).IsEqualTo(scans);
            await Assert.That(image.Cursor == (source.Id, source.End)).IsTrue();
            await VerifyCacheAsync(folder, image, last, token);
        }
        finally
        {
            folder.Delete(true);
        }
    }

    /// <summary>Rejects a cursor invalidated while reading the first generation.</summary>
    /// <param name="mode">Journal mutation.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("reset")]
    [Arguments("wrap")]
    [Arguments("rewind")]
    public async Task RejectsLostBaseline(string mode)
    {
        const ulong RootReference = 5;
        const ulong Child = 12;
        var source = new NtfsTableSource();
        var index = new NtfsIndex(source.Feed, RootReference);
        source.Changes.Add(NtfsTableSource.Record(Child, RootReference, "a", source.End, 1));
        source.AfterBlock = () =>
        {
            switch (mode)
            {
                case "reset":
                {
                    source.Id++;
                    break;
                }

                case "wrap":
                {
                    source.First = source.End;
                    break;
                }

                default:
                {
                    source.End--;
                    break;
                }
            }
        };
        await Assert.That(() => index.RefreshForPublication(CancellationToken.None)).Throws<InvalidDataException>();
        await Assert.That(source.Scans).IsEqualTo(1);
    }

    /// <summary>A native trim withholds provisional results while other failures propagate.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task DistinguishesTrimFromDeniedRead()
    {
        const int JournalEntryDeleted = 1181;
        const int AccessDenied = 5;
        const ulong RootReference = 5;
        var token = CancellationToken.None;
        var source = new NtfsTableSource();
        var feed = source.Feed;
        var index = new NtfsIndex(feed, RootReference);
        var start = index.RefreshForPublication(token);
        source.End++;
        source.AfterBlock = static () => throw new Win32Exception(JournalEntryDeleted);
        await Assert.That(feed.HasOnlyDataChanges(start, source.End, token)).IsFalse();
        source.AfterBlock = static () => throw new Win32Exception(AccessDenied);
        await Assert.That(() => index.RefreshForPublication(token)).Throws<Win32Exception>();
        await Assert.That(source.Scans).IsEqualTo(1);
    }

    /// <summary>Rejects ordered records on the wrong side of an intermediate native boundary.</summary>
    /// <param name="first">USN of the first record.</param>
    /// <param name="second">USN of the second record.</param>
    /// <param name="accepted">Records dispatched before the first invalid record.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(110, 115, 0)]
    [Arguments(101, 109, 1)]
    public async Task RejectsOverlappingBlocks(long first, long second, int accepted)
    {
        const long Start = 100;
        const long Middle = 110;
        const long End = 120;
        const int Header = 32;
        const int Watermark = 16;
        const uint Query = 0x900F4;
        var count = 0;
        int Read(uint control, ReadOnlySpan<byte> input, Span<byte> output)
        {
            if (control == Query)
            {
                output[..Header].Clear();
                BinaryPrimitives.WriteInt64LittleEndian(output[Watermark..], End);
                return Header;
            }

            var opening = BinaryPrimitives.ReadInt64LittleEndian(input) == Start;
            var record = NtfsTableSource.Record(1, 1, "test", opening ? first : second);
            BinaryPrimitives.WriteInt64LittleEndian(output, opening ? Middle : End);
            record.CopyTo(output[sizeof(long)..]);
            return record.Length + sizeof(long);
        }

        var feed = new NtfsFeed(Read);
        await Assert.That(() => feed.Replay((0, Start), (_, _, _, _, _, _) => count++, CancellationToken.None)).Throws<InvalidDataException>();
        await Assert.That(count).IsEqualTo(accepted);
    }

    /// <summary>Injects a discontinuity or splits a rename across two watermarks.</summary>
    /// <param name="source">Synthetic volume.</param>
    /// <param name="mode">Mutation type.</param>
    /// <param name="file">File reference.</param>
    /// <param name="parent">Directory reference.</param>
    /// <param name="stop">Interrupts the follow-up read after the old name was applied.</param>
    private static void Interrupt(NtfsTableSource source, string mode, ulong file, ulong parent, CancellationTokenSource stop)
    {
        const uint OldName = 0x1000;
        const uint NewName = 0x2000;
        const uint Link = 0x10000;
        if (mode == "reset")
        {
            source.Id++;
            return;
        }

        if (mode == "wrap")
        {
            source.End++;
            source.First = source.End;
            return;
        }

        source.Changes.Add(NtfsTableSource.Record(file, parent, "before.txt", source.End, mode == "link" ? Link : OldName));
        source.End++;
        source.AfterBlock = () =>
        {
            source.Changes.Clear();
            source.AfterBlock = null;
            if (mode == "trimmed")
            {
                const int JournalEntryDeleted = 1181;
                throw new Win32Exception(JournalEntryDeleted);
            }

            if (mode is "split" or CancelReplay)
            {
                source.Changes.Add(NtfsTableSource.Record(file, parent, "after.txt", source.End, NewName));
                source.End++;
                if (mode == CancelReplay)
                {
                    source.AfterBlock = () =>
                    {
                        source.AfterBlock = null;
                        stop.Cancel();
                    };
                }
            }
        };
    }
}
