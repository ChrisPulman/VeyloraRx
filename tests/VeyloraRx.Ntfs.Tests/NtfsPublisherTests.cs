// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Security.Principal;
using VeyloraRx.Ntfs;
using VeyloraRx.Search;

namespace VeyloraRx.Ntfs.Tests;

/// <summary>Verifies journal catch-up through the authenticated pipe and a real drive cache.</summary>
public sealed partial class NtfsLinkTests
{
    /// <summary>Withdraws a file during packing and commits only the reauthorized generation.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task PublishesReplayedGeneration()
    {
        const int Prefix = 2;
        const int Budget = 65_536;
        const uint BasicInfo = 0x8000;
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            using var process = Process.GetCurrentProcess();
            using var caller = WindowsIdentity.GetCurrent();
            var drive = folder.FullName[0];
            var root = NtfsAccess.ResolveDirectory(drive, @"\").GetValueOrDefault();
            var source = new NtfsTableSource();
            var first = Path.Join(folder.FullName, "first.txt");
            var last = Path.Join(folder.FullName, "last.txt");
            await File.WriteAllTextAsync(first, "a");
            await File.WriteAllTextAsync(last, "b");
            Populate(source, folder.CreateSubdirectory("empty"), root.Reference, false, first, last);
            var parent = NtfsAccess.ResolveDirectory(drive, folder.FullName[Prefix..] + @"\").GetValueOrDefault();
            var file = NtfsAccess.Resolve(drive, first.AsSpan(Prefix)).GetValueOrDefault();
            var packs = 0;
            var busy = false;
            var volumes = new Dictionary<char, NtfsPublisher>();
            var publisher = new NtfsPublisher(drive, root.Serial, root.Reference, source.Feed, Pack);
            volumes.Add(drive, publisher);
            var endpoint = Guid.NewGuid();
            var token = CancellationToken.None;
            var rejected = NtfsPublisher.OfferAsync(endpoint, static (_, _) => null, token);
            await Assert.That(await Fetch()).IsNull();
            await Assert.That(await rejected).IsFalse();
            await Assert.That(publisher.Build(':', token)).IsNull();
            await Assert.That(() => publisher.Build(drive, new(true))).Throws<OperationCanceledException>();
            var server = NtfsPublisher.OfferAsync(endpoint, (sid, letter) => sid == caller.User ? volumes[letter] : null, token);
            var image = await Fetch();
            await Assert.That(await server).IsTrue();
            await Assert.That(busy).IsTrue();
            await Assert.That(packs).IsEqualTo(Prefix);
            await Assert.That(source.Scans).IsEqualTo(1);
            await Assert.That(image!.Cursor).IsEqualTo((source.Id, source.End));
            await VerifyCacheAsync(folder, image, last, token);

            Task<NtfsImage?> Fetch() => NtfsClient.FetchAsync(endpoint, drive, Budget, (uint)process.SessionId, () => (uint)process.Id, token);

            byte[] Pack(IReadOnlyList<string> names)
            {
                packs++;
                if (packs == 1)
                {
                    busy = volumes[drive].Build(drive, CancellationToken.None) is null;
                    source.Changes.Add(NtfsTableSource.Record(file.Reference, parent.Reference, Path.GetFileName(first), source.End, BasicInfo, FileAttributes.Hidden));
                    source.End++;
                }

                return DrivePage.Create(names).Data;
            }
        }
        finally
        {
            folder.Delete(true);
        }
    }

    /// <summary>Never restages malformed data under a stationary or replaced journal.</summary>
    /// <param name="reset">Whether the journal identity changes while packing.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task RejectsUnstableGeneration(bool reset)
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var drive = folder.FullName[0];
            var root = NtfsAccess.ResolveDirectory(drive, @"\").GetValueOrDefault();
            var source = new NtfsTableSource();
            var file = Path.Join(folder.FullName, "single.txt");
            await File.WriteAllTextAsync(file, "a");
            Populate(source, folder.CreateSubdirectory("empty"), root.Reference, false, file);
            var calls = 0;
            var publisher = new NtfsPublisher(drive, root.Serial, root.Reference, source.Feed, _ =>
            {
                calls++;
                if (reset)
                {
                    source.Id++;
                }

                throw new InvalidDataException();
            });
            await Assert.That(() => publisher.Build(drive, CancellationToken.None)).Throws<InvalidDataException>();
            await Assert.That(calls).IsEqualTo(1);
        }
        finally
        {
            folder.Delete(true);
        }
    }

    /// <summary>Checks durable replay with the emitted page and watermark.</summary>
    /// <param name="folder">Temporary cache directory.</param>
    /// <param name="image">Received image.</param>
    /// <param name="last">Only authorized result.</param>
    /// <param name="token">Request lifetime.</param>
    /// <returns>Asynchronous assertions.</returns>
    private static async Task VerifyCacheAsync(DirectoryInfo folder, NtfsImage image, string last, CancellationToken token)
    {
        await Assert.That(image.Pages.Length).IsEqualTo(1);
        var path = Path.Join(folder.FullName, "index.dbrx");
        var volume = folder.Root.FullName;
        await using (var cache = await DriveCache.OpenAsync(path, token))
        {
            await cache.ReplacePagesAsync(volume, [DrivePage.Load(image.Pages[0], volume)], image.Cursor, token);
        }

        await VerifyReopenedAsync(folder, image, last, token);
    }

    /// <summary>Reads a previously committed generation without writing any replacement pages.</summary>
    /// <param name="folder">Temporary cache directory.</param>
    /// <param name="image">Expected checkpoint.</param>
    /// <param name="last">Expected authorized result.</param>
    /// <param name="token">Request lifetime.</param>
    /// <returns>Asynchronous assertions.</returns>
    private static async Task VerifyReopenedAsync(DirectoryInfo folder, NtfsImage image, string last, CancellationToken token)
    {
        const int Limit = 2;
        var path = Path.Join(folder.FullName, "index.dbrx");
        var volume = folder.Root.FullName;
        await using var reopened = await DriveCache.OpenAsync(path, token);
        var generation = reopened.ReadGeneration(volume);
        await Assert.That(generation.Cursor == image.Cursor).IsTrue();
        var matches = new List<string>();
        DrivePage.Load(generation.Pages[0], volume).Search(".txt", matches, Limit);
        await Assert.That(matches.Count).IsEqualTo(1);
        await Assert.That(matches[0]).IsEqualTo(last);
    }
}
