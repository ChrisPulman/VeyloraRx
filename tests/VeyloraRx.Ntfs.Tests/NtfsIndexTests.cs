// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Ntfs;
using static VeyloraRx.Ntfs.Tests.NtfsTableSource;

namespace VeyloraRx.Ntfs.Tests;

/// <summary>Checks the reference table against controlled binary MFT and journal responses.</summary>
public sealed partial class NtfsIndexTests
{
    /// <summary>Leaf used for nested paths.</summary>
    private const string Inside = "inside";

    /// <summary>Root reference.</summary>
    private const ulong Root = 5;

    /// <summary>Parent reference.</summary>
    private const ulong Parent = 12;

    /// <summary>File reference.</summary>
    private const ulong FileId = 20;

    /// <summary>Sequence bit of a reused MFT slot.</summary>
    private const ulong Reused = FileId | 0x1000000000000;

    /// <summary>Old rename event.</summary>
    private const uint Old = 0x1000;

    /// <summary>Completed rename with accumulated reasons.</summary>
    private const uint Moved = 0x80003000;

    /// <summary>File deleted and closed.</summary>
    private const uint Deleted = 0x80000200;

    /// <summary>Reconciles an overlapping rename and slot reuse without rebuilding the baseline.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ReconcilesNames()
    {
        var source = new NtfsTableSource();
        const string First = "first";
        source.Files.Add(Record(Root, Root, "."));
        source.Files.Add(Record(FileId, Parent, First));
        source.Files.Add(Record(Parent, Root, "new", Start + 1, Old, FileAttributes.Directory));
        source.Changes.Add(Record(Parent, Root, "old", Start, Old, FileAttributes.Directory));
        source.Changes.Add(Record(Parent, Root, "new", Start + 1, Moved, FileAttributes.Directory));
        var index = new NtfsIndex(source.Feed, Root);
        var position = index.Refresh(CancellationToken.None);
        await Assert.That(position.Next).IsEqualTo(source.End);
        await Assert.That(Names(index)[0]).IsEqualTo(@"\new\first");
        source.Changes.Clear();
        source.Changes.Add(Record(Parent, Root, "new", source.End, Old, FileAttributes.Directory));
        source.End++;
        source.Changes.Add(Record(Parent, Root, "final", source.End, Moved, FileAttributes.Directory));
        source.End++;
        source.Changes.Add(Record(FileId, Parent, First, source.End, 1));
        source.End++;
        source.Changes.Add(Record(Root, Root, ".", source.End));
        source.End++;
        _ = index.Refresh(CancellationToken.None);
        await Assert.That(Names(index)[0]).IsEqualTo(@"\final\first");
        source.Changes.Clear();
        source.Changes.Add(Record(Reused, Root, "second", source.End));
        source.End++;
        source.Changes.Add(Record(FileId, Parent, First, source.End, Deleted));
        source.End++;
        source.Changes.Add(Record(FileId, Parent, First, source.End, Deleted));
        source.End++;
        _ = index.Refresh(CancellationToken.None);
        var names = Names(index);
        await Assert.That(names.Count).IsEqualTo(1);
        await Assert.That(names[0]).IsEqualTo(@"\second");
        await Assert.That(source.Scans).IsEqualTo(1);
    }

    /// <summary>Rejects interrupted or malformed replay and forces the next operation to start from scratch.</summary>
    /// <param name="reason">Failure to inject.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("rename")]
    [Arguments("link")]
    [Arguments("past")]
    [Arguments("future")]
    [Arguments("reset")]
    [Arguments("cancel")]
    public async Task RebuildsAfterFailure(string reason)
    {
        const uint Link = 0x10000;
        const int Two = 2;
        var source = new NtfsTableSource();
        source.Files.Add(Record(FileId, Root, "original"));
        var index = new NtfsIndex(source.Feed, Root);
        _ = index.Refresh(CancellationToken.None);
        source.Changes.Add(Record(FileId, Root, "staged", Start));
        source.End += Two;
        source.Changes.Add(Record(
            Parent,
            Root,
            "invalid",
            reason switch { "past" => Start, "future" => source.End, _ => Start + 1 },
            reason switch { "link" => Link, "rename" => Old, _ => 0U }));
        if (reason == "reset")
        {
            source.Id++;
        }

        if (reason == "cancel")
        {
            await Assert.That(() => index.Refresh(new(true))).Throws<OperationCanceledException>();
        }
        else
        {
            await Assert.That(() => index.Refresh(CancellationToken.None)).Throws<InvalidDataException>();
        }

        await Assert.That(() => Names(index)).Throws<InvalidOperationException>();
        source.Changes.Clear();
        _ = index.Refresh(CancellationToken.None);
        await Assert.That(Names(index)[0]).IsEqualTo(@"\original");
        await Assert.That(source.Scans).IsEqualTo(Two);
    }

    /// <summary>A data change does not finish a rename whose destination was lost.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsUnpairedRename()
    {
        var source = new NtfsTableSource();
        source.Changes.Add(Record(FileId, Root, "before", Start, Old));
        source.Changes.Add(Record(FileId, Root, "before", Start + 1, 1));
        var index = new NtfsIndex(source.Feed, Root);
        await Assert.That(() => index.Refresh(CancellationToken.None)).Throws<InvalidDataException>();
        await Assert.That(() => Names(index)).Throws<InvalidOperationException>();
    }

    /// <summary>Rejects missing, invalid and cyclic parent chains.</summary>
    /// <param name="scenario">Parentage error.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("missing")]
    [Arguments("file")]
    [Arguments("cycle")]
    public async Task RejectsBrokenChain(string scenario)
    {
        var source = new NtfsTableSource();
        source.Files.Add(Record(FileId, Parent, "leaf"));
        if (scenario != "missing")
        {
            source.Files.Add(Record(Parent, Parent, "loop", attributes: scenario == "file" ? FileAttributes.Normal : FileAttributes.Directory));
        }

        var index = new NtfsIndex(source.Feed, Root);
        _ = index.Refresh(CancellationToken.None);
        await Assert.That(() => Names(index)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that unchanged journal polls do not allocate a fresh callback.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task IdlePollsReuseCallback()
    {
        const int Polls = 1_000;
        var source = new NtfsTableSource();
        var index = new NtfsIndex(source.Feed, Root);
        _ = index.Refresh(CancellationToken.None);
        _ = index.Refresh(CancellationToken.None);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var poll = 0; poll < Polls; poll++)
        {
            _ = index.Refresh(CancellationToken.None);
        }

        var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        await Assert.That(bytes).IsEqualTo(0L);
    }

    /// <summary>Checks table limits and component validation.</summary>
    /// <param name="mode">Limit or malformed name.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("count")]
    [Arguments("size")]
    [Arguments("rename")]
    [Arguments("name")]
    public async Task Limits(string mode)
    {
        var source = new NtfsTableSource();
        if (mode == "rename")
        {
            source.Changes.Add(Record(FileId, Root, "x", Start, Old));
        }
        else
        {
            source.Files.Add(Record(FileId, Root, mode == "name" ? ".." : "abc"));
        }

        var index = new NtfsIndex(source.Feed, Root) { MaximumEntries = mode is "count" or "rename" ? 0 : 1, MaximumCharacters = 1 };
        await Assert.That(() => index.Refresh(CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>Flushes full and partial groups while excluding hidden ancestors and files.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task BatchesCandidates()
    {
        var source = new NtfsTableSource();
        source.Files.Add(Record(Parent, Root, "private", attributes: FileAttributes.Hidden | FileAttributes.Directory));
        source.Files.Add(Record(FileId, Parent, Inside));
        source.Files.Add(Record(Reused, Root, "hidden", attributes: FileAttributes.Hidden));
        for (var i = 0; i <= NtfsAccess.BatchSize; i++)
        {
            source.Files.Add(Record((ulong)(Start + i), Root, $"item{i}"));
        }

        var index = new NtfsIndex(source.Feed, Root);
        _ = index.Refresh(CancellationToken.None);
        var names = Names(index);
        await Assert.That(names.Count).IsEqualTo(NtfsAccess.BatchSize + 1);
        await Assert.That(names[0]).IsEqualTo(@"\item0");
    }

    /// <summary>Does not split a second long sibling group across window boundaries.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task AdjacentSiblingRuns()
    {
        const int Parents = 2;
        var size = (NtfsAccess.BatchSize / Parents) + 1;
        var source = new NtfsTableSource();
        source.Files.Add(Record(Parent, Root, Inside, attributes: FileAttributes.Directory));
        for (var i = 0; i < size * Parents; i++)
        {
            source.Files.Add(Record(FileId + (ulong)i, i < size ? Root : Parent, $"candidate{i}"));
        }

        var index = new NtfsIndex(source.Feed, Root);
        _ = index.Refresh(CancellationToken.None);
        var groups = new List<int>();
        _ = index.Visit(
            (_, _, files, _) =>
            {
                groups.Add(files.Length);
                return 0;
            },
            static (_, _, _, _) => { },
            CancellationToken.None);
        await Assert.That(groups.SequenceEqual([size, size])).IsTrue();
    }

    /// <summary>Groups interleaved siblings but preserves table order, exact identities and per-file link counts.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task InterleavedCandidates()
    {
        const int Extra = 3;
        const int ExpectedCalls = 4;
        const int Rejected = 7;
        var source = new NtfsTableSource();
        source.Files.Add(Record(Parent, Root, Inside, attributes: FileAttributes.Directory));
        var expected = new List<(string Path, ulong Reference, uint Links)>();
        for (var i = 0; i < NtfsAccess.BatchSize + Extra; i++)
        {
            var reference = FileId + (ulong)i;
            var name = $"candidate{i}";
            var nested = (i & 1) != 0;
            source.Files.Add(Record(reference, nested ? Parent : Root, name));
            if (i != Rejected)
            {
                expected.Add((nested ? $@"\inside\{name}" : $@"\{name}", reference, (uint)reference));
            }
        }

        var index = new NtfsIndex(source.Feed, Root);
        var position = index.Refresh(CancellationToken.None);
        var calls = 0;
        var actual = new List<(string Path, ulong Reference, uint Links)>();
        var visited = index.Visit(
            (_, _, files, links) =>
            {
                calls++;
                ulong mask = 0;
                for (var slot = 0; slot < files.Length; slot++)
                {
                    links[slot] = (uint)files[slot].Reference;
                    if (files[slot].Reference != FileId + Rejected)
                    {
                        mask |= 1UL << slot;
                    }
                }

                return mask;
            },
            (path, name, file, links) => actual.Add((string.Concat(path, name), file, links)),
            CancellationToken.None);
        await Assert.That(visited).IsEqualTo(position);
        await Assert.That(calls).IsEqualTo(ExpectedCalls);
        await Assert.That(actual.SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Uses real directory and file IDs to check permissions and reject a changed checkpoint.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task AuthorizesPrimaryNames()
    {
        const int Prefix = 2;
        const string Leaf = "kernel32.dll";
        var directory = $@"{Environment.SystemDirectory[Prefix..]}\";
        var drive = Environment.SystemDirectory[0];
        var parent = NtfsAccess.ResolveDirectory(drive, @"\").GetValueOrDefault();
        var source = new NtfsTableSource();
        var index = new NtfsIndex(source.Feed, parent.Reference);
        var current = @"\";
        foreach (var part in directory.Split('\\', StringSplitOptions.RemoveEmptyEntries))
        {
            current = $@"{current}{part}\";
            var child = NtfsAccess.ResolveDirectory(drive, current).GetValueOrDefault();
            source.Files.Add(Record(child.Reference, parent.Reference, part, attributes: FileAttributes.Directory));
            parent = child;
        }

        var path = $"{directory}{Leaf}";
        var file = NtfsAccess.Resolve(drive, path).GetValueOrDefault();
        source.Files.Add(Record(file.Reference, parent.Reference, Leaf));
        source.Files.Add(Record(FileId, parent.Reference, "missing"));
        var position = index.Refresh(CancellationToken.None);
        var visible = new List<string>();
        var verified = index.VisitVerified(drive, file.Serial, (folder, name) => visible.Add(string.Concat(folder, name)), CancellationToken.None);
        await Assert.That(verified).IsEqualTo(position);
        await Assert.That(visible.Count).IsEqualTo(1);
        await Assert.That(visible[0]).IsEqualTo(path);
        source.End++;
        await Assert.That(() => index.VisitVerified(drive, file.Serial, static (_, _) => { }, CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>Captures trusted raw names solely for the fixture.</summary>
    /// <param name="index">Reconciled table.</param>
    /// <returns>Candidate paths.</returns>
    private static List<string> Names(NtfsIndex index)
    {
        var names = new List<string>();
        _ = index.Visit(
            static (_, _, entries, links) =>
            {
                links.Fill(1);
                return ulong.MaxValue >> (NtfsAccess.BatchSize - entries.Length);
            },
            (directory, name, _, _) => names.Add(string.Concat(directory, name)),
            CancellationToken.None);
        return names;
    }
}
