// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Ntfs;
using VeyloraRx.Search;

namespace VeyloraRx.Ntfs.Tests;

/// <summary>Exercises packed generations with real file identities.</summary>
public sealed partial class NtfsLinkTests
{
    /// <summary>Verifies the cache can search a permitted alias and never sees a hidden alias.</summary>
    /// <param name="hidden">Filter the secondary folder from the table.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task PacksAuthorizedAliases(bool hidden)
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            const int Prefix = 2;
            const int Limit = 10;
            var drive = folder.FullName[0];
            var source = new NtfsTableSource();
            var root = NtfsAccess.ResolveDirectory(drive, @"\").GetValueOrDefault();
            var index = new NtfsIndex(source.Feed, root.Reference);
            var secondary = folder.CreateSubdirectory("secondary");
            var file = Path.Combine(folder.FullName, "original.txt");
            var single = Path.Combine(folder.FullName, "single.txt");
            var alias = Path.Combine(secondary.FullName, "other.txt");
            await File.WriteAllTextAsync(file, "fixture", CancellationToken.None);
            await File.WriteAllTextAsync(single, "single", CancellationToken.None);
            await Assert.That(NativeMethods.CreateHardLink(alias, file, 0)).IsNotEqualTo(0);
            Populate(source, secondary, root.Reference, hidden, file, single);
            _ = index.Refresh(CancellationToken.None);
            var image = index.BuildImage(drive, root.Serial, static names => DrivePage.Create(names).Data, CancellationToken.None);
            await Assert.That(image.Serial).IsEqualTo(root.Serial);
            await Assert.That(image.Cursor).IsEqualTo((source.Id, source.End));
            var results = new List<string>();
            await Assert.That(image.Pages.Length).IsEqualTo(1);
            DrivePage.Load(image.Pages[0], folder.Root.FullName).Search(".txt", results, Limit);
            string[] expected = hidden ? [file, single] : [file, single, alias];
            await Assert.That(results.Count).IsEqualTo(expected.Length);
            await Assert.That(new HashSet<string>(results, StringComparer.Ordinal).SetEquals(expected)).IsTrue();
            var identity = NtfsAccess.Resolve(drive, file.AsSpan(Prefix)).GetValueOrDefault();
            const uint LinkCount = 2;
            var writer = new NtfsPageWriter(static _ => [1]);
            await Assert.That(index.VisibleDirectory(drive, $@"{folder.FullName[Prefix..]}\missing\")).IsFalse();
            await Assert.That(() => index.Expand(file, identity, uint.MaxValue, writer, CancellationToken.None)).Throws<InvalidDataException>();
            await Assert.That(() => index.Expand(file.ToUpperInvariant(), identity, LinkCount, writer, CancellationToken.None)).Throws<InvalidDataException>();
            await Assert.That(() => index.BuildImage(drive, root.Serial ^ 1, static _ => [1], CancellationToken.None)).Throws<InvalidDataException>();
            await Assert.That(() => index.BuildImage(
                drive,
                root.Serial,
                _ =>
                {
                    source.End++;
                    return [1];
                },
                CancellationToken.None)).Throws<InvalidDataException>();
        }
        finally
        {
            folder.Delete(true);
        }
    }

    /// <summary>Rejects drive removal or reassignment after staging, even with an unchanged journal.</summary>
    /// <param name="removed">Simulate removal instead of a different serial number.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task RechecksRootBeforePublication(bool removed)
    {
        const uint Serial = 31;
        const ulong Root = 5;
        const int BothChecks = 2;
        var source = new NtfsTableSource();
        var checks = 0;
        (uint, ulong)? Resolve(char _)
        {
            checks++;
            if (checks == BothChecks)
            {
                return removed ? null : (Serial + 1, Root);
            }

            return (Serial, Root);
        }

        var index = new NtfsIndex(source.Feed, Root) { ResolveRoot = Resolve };
        var token = CancellationToken.None;
        var start = index.Refresh(token);
        await Assert.That(() => index.BuildImage('R', Serial, static _ => [1], token)).Throws<InvalidDataException>();
        await Assert.That(checks).IsEqualTo(BothChecks);
        var recovered = index.BuildImage('R', Serial, static _ => [1], token);
        await Assert.That(recovered.Cursor).IsEqualTo(start);
        await Assert.That(recovered.Serial).IsEqualTo(Serial);
    }

    /// <summary>Splits at both record and byte bounds and refuses overflow.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task BoundsPackedPages()
    {
        const int PageSize = 2_048;
        const int Capacity = 32_767;
        const int Overflow = 257;
        var writer = new NtfsPageWriter(static _ => [1]);
        await Assert.That(writer.Finish().Length).IsEqualTo(0);
        for (var i = 0; i < PageSize; i++)
        {
            writer.Add("a");
        }

        var path = new string('b', Capacity);
        for (var i = 0; i < Overflow; i++)
        {
            writer.Add(path);
        }

        const int Pages = 3;
        await Assert.That(writer.Finish().Length).IsEqualTo(Pages);
        writer.Remaining = 0;
        writer.Add("c");
        await Assert.That(() => writer.Finish()).Throws<InvalidDataException>();
    }

    /// <summary>Builds the binary MFT fixture using the real ancestor IDs.</summary>
    /// <param name="source">Binary record source.</param>
    /// <param name="secondary">Alias directory below the primary parent.</param>
    /// <param name="parent">Root reference.</param>
    /// <param name="hidden">Mark the alias parent hidden.</param>
    /// <param name="files">Primary files.</param>
    private static void Populate(NtfsTableSource source, DirectoryInfo secondary, ulong parent, bool hidden, params string[] files)
    {
        const int Prefix = 2;
        var current = @"\";
        var drive = secondary.FullName[0];
        foreach (var part in secondary.Parent!.FullName[Prefix..].Split('\\', StringSplitOptions.RemoveEmptyEntries))
        {
            current = $@"{current}{part}\";
            var child = NtfsAccess.ResolveDirectory(drive, current).GetValueOrDefault();
            source.Files.Add(NtfsTableSource.Record(child.Reference, parent, part, attributes: FileAttributes.Directory));
            parent = child.Reference;
        }

        var directory = NtfsAccess.ResolveDirectory(drive, $@"{secondary.FullName[Prefix..]}\").GetValueOrDefault();
        var flags = hidden ? FileAttributes.Directory | FileAttributes.Hidden : FileAttributes.Directory;
        source.Files.Add(NtfsTableSource.Record(directory.Reference, parent, secondary.Name, attributes: flags));
        foreach (var file in files)
        {
            var identity = NtfsAccess.Resolve(drive, file.AsSpan(Prefix)).GetValueOrDefault();
            source.Files.Add(NtfsTableSource.Record(identity.Reference, parent, Path.GetFileName(file)));
        }
    }
}
