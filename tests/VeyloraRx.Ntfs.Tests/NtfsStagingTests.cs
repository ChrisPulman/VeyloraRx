// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Ntfs;

namespace VeyloraRx.Ntfs.Tests;

/// <summary>Checks journal movement while a user-specific generation is staged.</summary>
public sealed partial class NtfsLinkTests
{
    /// <summary>Confirms a write during encoding advances the image without rescanning the table.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task WriteDuringEncoding()
    {
        const int Prefix = 2;
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var drive = folder.FullName[0];
            var root = NtfsAccess.ResolveDirectory(drive, @"\").GetValueOrDefault();
            var parent = NtfsAccess.ResolveDirectory(drive, $@"{folder.FullName[Prefix..]}\").GetValueOrDefault();
            var file = Path.Combine(folder.FullName, "document.txt");
            await File.WriteAllTextAsync(file, "fixture", CancellationToken.None);
            var identity = NtfsAccess.Resolve(drive, file.AsSpan(Prefix)).GetValueOrDefault();
            var source = new NtfsTableSource();
            Populate(source, folder.CreateSubdirectory("secondary"), root.Reference, false, file);
            var index = new NtfsIndex(source.Feed, root.Reference);
            var start = index.Refresh(CancellationToken.None);
            var image = index.BuildImage(
                drive,
                root.Serial,
                names =>
                {
                    source.Changes.Add(NtfsTableSource.Record(identity.Reference, parent.Reference, Path.GetFileName(file), source.End, 1));
                    source.End++;
                    return Search.DrivePage.Create(names).Data;
                },
                CancellationToken.None);
            await Assert.That(image.Cursor).IsEqualTo((source.Id, start.Next + 1));
            await Assert.That(image.Pages.Length).IsEqualTo(1);
            await Assert.That(index.Refresh(CancellationToken.None)).IsEqualTo(image.Cursor);
            await Assert.That(source.Scans).IsEqualTo(1);
        }
        finally
        {
            folder.Delete(true);
        }
    }

    /// <summary>Accepts only verified writes to known primary names.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ConfirmStagedWrites()
    {
        const ulong Root = 1;
        const ulong FileId = 2;
        const ulong HiddenId = 3;
        const string Name = "report.txt";
        const uint Write = 1;
        const uint Rename = 0x2000;
        var source = new NtfsTableSource();
        source.Files.Add(NtfsTableSource.Record(FileId, Root, Name));
        source.Files.Add(NtfsTableSource.Record(HiddenId, Root, "hidden", attributes: FileAttributes.Hidden));
        var index = new NtfsIndex(source.Feed, Root);
        var start = index.Refresh(CancellationToken.None);
        source.End++;
        source.Id++;
        await Assert.That(() => index.Confirm(start, CancellationToken.None)).Throws<InvalidDataException>();
        source.Id--;
        foreach (var record in new[]
        {
            NtfsTableSource.Record(ulong.MaxValue, Root, Name, start.Next, Write),
            NtfsTableSource.Record(FileId, HiddenId, Name, start.Next, Write),
            NtfsTableSource.Record(FileId, Root, "REPORT.txt", start.Next, Write),
            NtfsTableSource.Record(FileId, Root, string.Empty, start.Next, Write),
            NtfsTableSource.Record(HiddenId, Root, "hidden", start.Next, Write),
            NtfsTableSource.Record(FileId, Root, Name, start.Next, Write | Rename),
        })
        {
            source.Changes.Clear();
            source.Changes.Add(record);
            await Assert.That(() => index.Confirm(start, CancellationToken.None)).Throws<InvalidDataException>();
        }

        source.Changes.Clear();
        source.Changes.Add(NtfsTableSource.Record(FileId, Root, Name, start.Next, Write));
        var end = index.Confirm(start, CancellationToken.None);
        await Assert.That(end).IsEqualTo((source.Id, source.End));
        await Assert.That(index.Visit(static (_, _, _, _) => 0, static (_, _, _, _) => { }, CancellationToken.None)).IsEqualTo(start);
        await Assert.That(index.Refresh(CancellationToken.None)).IsEqualTo(end);
        await Assert.That(source.Scans).IsEqualTo(1);
    }
}
