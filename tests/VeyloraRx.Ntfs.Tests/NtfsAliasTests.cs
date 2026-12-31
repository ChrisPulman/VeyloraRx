// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.AccessControl;
using System.Security.Principal;
using VeyloraRx.Ntfs;
using VeyloraRx.Search;

namespace VeyloraRx.Ntfs.Tests;

/// <summary>Exercises link discovery without listing the primary directory.</summary>
public sealed partial class NtfsLinkTests
{
    /// <summary>Retained name under the restricted directory.</summary>
    private const string PrimaryLeaf = "primary.txt";

    /// <summary>Only the visible alias survives the persistent search cache.</summary>
    /// <param name="hidden">Filter the directory in the table instead of denying listing.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task RecoversVisibleAlias(bool hidden)
    {
        const int Prefix = 2;
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var restricted = folder.CreateSubdirectory("private");
            var primary = Path.Join(restricted.FullName, PrimaryLeaf);
            var alias = Path.Join(folder.FullName, "visible.txt");
            await File.WriteAllTextAsync(primary, PrimaryLeaf);
            await Assert.That(NativeMethods.CreateHardLink(alias, primary, 0)).IsNotEqualTo(0);
            var drive = folder.FullName[0];
            var root = NtfsAccess.ResolveDirectory(drive, @"\").GetValueOrDefault();
            var relative = restricted.FullName[Prefix..] + @"\";
            var parent = NtfsAccess.ResolveDirectory(drive, relative).GetValueOrDefault();
            var identity = NtfsAccess.Resolve(drive, primary.AsSpan(Prefix)).GetValueOrDefault();
            var source = new NtfsTableSource();
            Populate(source, restricted, root.Reference, hidden);
            source.Files.Add(NtfsTableSource.Record(identity.Reference, parent.Reference, PrimaryLeaf));
            var index = new NtfsIndex(source.Feed, root.Reference);
            _ = index.Refresh(CancellationToken.None);
            using var account = WindowsIdentity.GetCurrent();
            var original = restricted.GetAccessControl(AccessControlSections.Access);
            try
            {
                if (!hidden)
                {
                    var acl = restricted.GetAccessControl(AccessControlSections.Access);
                    acl.AddAccessRule(new(account.User!, FileSystemRights.ListDirectory, AccessControlType.Deny));
                    restricted.SetAccessControl(acl);
                    await Assert.That(NtfsAccess.ResolveDirectory(drive, relative)).IsNull();
                }

                await Assert.That(NtfsAccess.Resolve(drive, alias.AsSpan(Prefix))).IsEqualTo(identity);
                var image = index.BuildImage(drive, root.Serial, static names => DrivePage.Create(names).Data, CancellationToken.None);
                await VerifyCacheAsync(folder, image, alias, CancellationToken.None);
            }
            finally
            {
                original.SetSecurityDescriptorBinaryForm(original.GetSecurityDescriptorBinaryForm(), AccessControlSections.Access);
                restricted.SetAccessControl(original);
            }
        }
        finally
        {
            folder.Delete(true);
        }
    }

    /// <summary>Discards the first packed image when an authorized alternate name changes during encoding.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RestagesConcurrentAliasChange()
    {
        const int Prefix = 2;
        const int Attempts = 2;
        const uint Link = 0x10000;
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var restricted = folder.CreateSubdirectory("hidden");
            var primary = Path.Join(restricted.FullName, PrimaryLeaf);
            var before = Path.Join(folder.FullName, "before.txt");
            var after = Path.Join(folder.FullName, "after.txt");
            await File.WriteAllTextAsync(primary, PrimaryLeaf);
            await Assert.That(NativeMethods.CreateHardLink(before, primary, 0)).IsNotEqualTo(0);
            var drive = folder.FullName[0];
            var root = NtfsAccess.ResolveDirectory(drive, @"\").GetValueOrDefault();
            var parent = NtfsAccess.ResolveDirectory(drive, restricted.FullName[Prefix..] + @"\").GetValueOrDefault();
            var identity = NtfsAccess.Resolve(drive, primary.AsSpan(Prefix)).GetValueOrDefault();
            var source = new NtfsTableSource();
            Populate(source, restricted, root.Reference, true);
            source.Files.Add(NtfsTableSource.Record(identity.Reference, parent.Reference, PrimaryLeaf));
            var packs = 0;
            var publisher = new NtfsPublisher(drive, root.Serial, root.Reference, source.Feed, Pack);
            var image = publisher.Build(drive, CancellationToken.None)!;
            await Assert.That(packs).IsEqualTo(Attempts);
            await Assert.That(source.Scans).IsEqualTo(Attempts);
            await Assert.That(image.Cursor).IsEqualTo((source.Id, source.End));
            await VerifyCacheAsync(folder, image, after, CancellationToken.None);

            byte[] Pack(IReadOnlyList<string> names)
            {
                packs++;
                if (packs == 1)
                {
                    File.Move(before, after);
                    source.Changes.Add(NtfsTableSource.Record(identity.Reference, parent.Reference, PrimaryLeaf, source.End, Link));
                    source.End++;

                    // The confirmation pass reads the same interval as the subsequent table refresh.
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

    /// <summary>Rechecks single-name files when the journal reports a new hard link.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RechecksNewHardLink()
    {
        const int Prefix = 2;
        const uint Link = 0x10000;
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var restricted = folder.CreateSubdirectory("filtered");
            var primary = Path.Join(restricted.FullName, PrimaryLeaf);
            var alias = Path.Join(folder.FullName, "new.txt");
            await File.WriteAllTextAsync(primary, PrimaryLeaf);
            var drive = folder.FullName[0];
            var root = NtfsAccess.ResolveDirectory(drive, @"\").GetValueOrDefault();
            var parent = NtfsAccess.ResolveDirectory(drive, restricted.FullName[Prefix..] + @"\").GetValueOrDefault();
            var identity = NtfsAccess.Resolve(drive, primary.AsSpan(Prefix)).GetValueOrDefault();
            var source = new NtfsTableSource();
            Populate(source, restricted, root.Reference, true);
            source.Files.Add(NtfsTableSource.Record(identity.Reference, parent.Reference, PrimaryLeaf));
            var publisher = new NtfsPublisher(drive, root.Serial, root.Reference, source.Feed, static names => DrivePage.Create(names).Data);
            var token = CancellationToken.None;
            await Assert.That(publisher.Build(drive, token)!.Pages.Length).IsEqualTo(0);
            await Assert.That(publisher.Build(drive, token)!.Pages.Length).IsEqualTo(0);
            await Assert.That(source.Scans).IsEqualTo(1);
            await Assert.That(NativeMethods.CreateHardLink(alias, primary, 0)).IsNotEqualTo(0);
            source.Changes.Add(NtfsTableSource.Record(identity.Reference, parent.Reference, PrimaryLeaf, source.End, Link));
            source.End++;
            source.AfterBlock = source.Changes.Clear;
            await VerifyCacheAsync(folder, publisher.Build(drive, token)!, alias, token);
        }
        finally
        {
            folder.Delete(true);
        }
    }

    /// <summary>Rejects malformed link buffers before any path reaches authorization.</summary>
    /// <param name="size">Native response length.</param>
    /// <param name="count">Link count in the response.</param>
    /// <param name="expected">Expected link count.</param>
    /// <param name="length">Characters in the first name.</param>
    /// <param name="offset">Offset of the second entry.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(0, 1, 1, 1, 0)]
    [Arguments(8, 2, 1, 1, 0)]
    [Arguments(8, 1, 1, 1, 0)]
    [Arguments(30, 1, 1, 2, 0)]
    [Arguments(30, 1, 1, 0, 0)]
    [Arguments(30, 1, 1, 1, 24)]
    [Arguments(30, 2, 2, 1, 16)]
    [Arguments(30, 2, 2, 1, 32)]
    public async Task RejectsInvalidLinkSet(int size, byte count, uint expected, byte length, byte offset)
    {
        const int Capacity = 30;
        const int Count = 4;
        const int Offset = 8;
        const int Length = 24;
        const int Name = 28;
        var data = new byte[Capacity];
        data[Count] = count;
        data[Offset] = offset;
        data[Length] = length;
        data[Name] = (byte)'a';
        var seen = 0;
        await Assert.That(() => NtfsAccess.ParseLinks(data.AsSpan(0, size), 1, expected, (_, _, _) => seen++, CancellationToken.None)).Throws<InvalidDataException>();
        await Assert.That(seen).IsEqualTo(0);
    }

    /// <summary>Stale references, a different volume and single names cannot introduce an alias.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsUnverifiedAlternatives()
    {
        const int Prefix = 2;
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var file = Path.Join(folder.FullName, "single.txt");
            await File.WriteAllTextAsync(file, "single");
            var drive = file[0];
            var identity = NtfsAccess.Resolve(drive, file.AsSpan(Prefix)).GetValueOrDefault();
            var seen = 0;
            var token = CancellationToken.None;
            Action<ulong, ulong, ReadOnlySpan<char>> count = (_, _, _) => seen++;
            _ = NtfsAccess.Alternatives(drive, identity.Serial, ulong.MaxValue, count, token);
            _ = NtfsAccess.Alternatives(drive, identity.Serial ^ 1, identity.Reference, count, token);
            _ = NtfsAccess.Alternatives(drive, identity.Serial, identity.Reference, count, token);
            await Assert.That(seen).IsEqualTo(0);
            await Assert.That(() => NtfsAccess.ReadLinks(0, identity.Reference, 1, count, token)).Throws<InvalidDataException>();
        }
        finally
        {
            folder.Delete(true);
        }
    }
}
