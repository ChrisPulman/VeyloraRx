// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Ntfs;
using VeyloraRx.Search;

namespace VeyloraRx.Ntfs.Tests;

/// <summary>Checks aliases added while an authorized generation is being packed.</summary>
public sealed partial class NtfsLinkTests
{
    /// <summary>Restages a newly created link before persisting the authorized names and cursor.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task PublishesAliasAddedDuringPacking()
    {
        const int Prefix = 2;
        const int Attempts = 2;
        const uint Link = 0x10000;
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var restricted = folder.CreateSubdirectory("hidden");
            var primary = Path.Join(restricted.FullName, PrimaryLeaf);
            var existing = Path.Join(folder.FullName, "existing.txt");
            var added = Path.Join(folder.FullName, "added.txt");
            await File.WriteAllTextAsync(primary, PrimaryLeaf, CancellationToken.None);
            await Assert.That(NativeMethods.CreateHardLink(existing, primary, 0)).IsNotEqualTo(0);
            var drive = folder.FullName[0];
            var root = NtfsAccess.ResolveDirectory(drive, @"\").GetValueOrDefault();
            var parent = NtfsAccess.ResolveDirectory(drive, restricted.FullName[Prefix..] + @"\").GetValueOrDefault();
            var identity = NtfsAccess.Resolve(drive, primary.AsSpan(Prefix)).GetValueOrDefault();
            var source = new NtfsTableSource();
            Populate(source, restricted, root.Reference, true);
            source.Files.Add(NtfsTableSource.Record(identity.Reference, parent.Reference, PrimaryLeaf));
            var packs = 0;
            var token = CancellationToken.None;
            var publisher = new NtfsPublisher(drive, root.Serial, root.Reference, source.Feed, Pack);
            var image = publisher.Build(drive, token)!;
            await Assert.That(packs).IsEqualTo(Attempts);
            await Assert.That(source.Scans).IsEqualTo(Attempts);
            await Assert.That(image.Cursor).IsEqualTo((source.Id, source.End));
            await Assert.That(image.Pages.Length).IsEqualTo(1);
            await CheckAliasCacheAsync(folder, image, existing, added);

            byte[] Pack(IReadOnlyList<string> names)
            {
                packs++;
                if (packs == 1)
                {
                    if (NativeMethods.CreateHardLink(added, primary, 0) == 0)
                    {
                        throw new IOException("Could not create the fixture hard link.");
                    }

                    source.Changes.Add(NtfsTableSource.Record(identity.Reference, parent.Reference, PrimaryLeaf, source.End, Link));
                    source.End++;
                    source.AfterBlock = () => source.AfterBlock = source.Changes.Clear;
                }

                return DrivePage.Create(names).Data;
            }
        }
        finally
        {
            folder.Delete(true);
        }
    }

    /// <summary>Checks the committed alias set after reopening the cache.</summary>
    /// <param name="folder">Fixture root.</param>
    /// <param name="image">Final staged generation.</param>
    /// <param name="existing">Existing alias.</param>
    /// <param name="added">New alias.</param>
    /// <returns>Asynchronous assertions.</returns>
    private static async Task CheckAliasCacheAsync(DirectoryInfo folder, NtfsImage image, string existing, string added)
    {
        const int Names = 2;
        var token = CancellationToken.None;
        var cachePath = Path.Join(folder.FullName, "aliases.dbrx");
        var volume = folder.Root.FullName;
        await using (var cache = await DriveCache.OpenAsync(cachePath, token))
        {
            await cache.ReplacePagesAsync(volume, [DrivePage.Load(image.Pages[0], volume)], image.Cursor, token);
        }

        await using var reopened = await DriveCache.OpenAsync(cachePath, token);
        var generation = reopened.ReadGeneration(volume);
        await Assert.That(generation.Cursor).IsEqualTo(image.Cursor);
        var matches = new List<string>();
        DrivePage.Load(generation.Pages[0], volume).Search(".txt", matches, Names);
        await Assert.That(matches.Count).IsEqualTo(Names);
        await Assert.That(new HashSet<string>(matches, StringComparer.OrdinalIgnoreCase).SetEquals([existing, added])).IsTrue();
    }
}
