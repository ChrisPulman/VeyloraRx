// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Shelf;

namespace VeyloraRx.Tests;

/// <summary>Checks attribute search against existing folder metadata.</summary>
public sealed class AttributeQueryTests
{
    /// <summary>A synthetic path that does not need file system access.</summary>
    private const string Path = @"C:\Pictures\sample.txt";

    /// <summary>The sample filename.</summary>
    private const string SampleName = "sample.txt";

    /// <summary>The sample length in bytes.</summary>
    private const int SampleSize = 42;

    /// <summary>Checks each supported attribute with and without the requested flag.</summary>
    /// <param name="name">Attribute expression.</param>
    /// <param name="flag">The corresponding Windows attribute.</param>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    [Arguments("offline", FileAttributes.Offline)]
    [Arguments("pinned", SyncState.Pinned)]
    [Arguments("unpinned", SyncState.Unpinned)]
    [Arguments("readonly", FileAttributes.ReadOnly)]
    [Arguments("hidden", FileAttributes.Hidden)]
    [Arguments("archive", FileAttributes.Archive)]
    [Arguments("compressed", FileAttributes.Compressed)]
    [Arguments("encrypted", FileAttributes.Encrypted)]
    [Arguments("reparse", FileAttributes.ReparsePoint)]
    [Arguments("system", FileAttributes.System)]
    public async Task AttributeRequiresMatchingFlag(string name, FileAttributes flag)
    {
        var present = new FolderItem(SampleName, false, SampleSize, 0) { Attributes = flag };
        var absent = new FolderItem(SampleName, false, SampleSize, 0) { Attributes = FileAttributes.Normal };
        var lower = FileQuery.Parse($"attr:{name}")!;
        var upper = FileQuery.Parse($"ATTR:{name.ToUpperInvariant()}")!;
        await Assert.That(lower.Matches(Path, present, static () => false, CancellationToken.None)).IsTrue();
        await Assert.That(upper.Matches(Path, present, static () => false, CancellationToken.None)).IsTrue();
        await Assert.That(lower.Matches(Path, absent, static () => false, CancellationToken.None)).IsFalse();
        await Assert.That(lower.ReadsContent).IsFalse();

        var prefix = FileQuery.Parse($"attr:x{name[1..]}")!;
        var suffix = FileQuery.Parse($"attr:{name[..^1]}x")!;
        await Assert.That(prefix.MatchesFolder(string.Empty, present, CancellationToken.None)).IsFalse();
        await Assert.That(suffix.MatchesFolder(string.Empty, present, CancellationToken.None)).IsFalse();
    }

    /// <summary>Preserves filename search for unrecognized operator names.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task UnknownOperatorsPreserveOrdinarySearch()
    {
        string[] operators = ["glob", "name", "ext", "path", "attr", "size", "modified", "content"];
        await Assert.That(FileQuery.Parse("x:value")).IsNull();
        await Assert.That(FileQuery.Parse("date:today")).IsNull();
        await Assert.That(FileQuery.Parse("open:true")).IsNull();
        await Assert.That(FileQuery.Parse("owner:me")).IsNull();
        await Assert.That(FileQuery.Parse("status:pending")).IsNull();
        foreach (var word in operators)
        {
            await Assert.That(FileQuery.Parse($"{word}:value")).IsNotNull();
            await Assert.That(FileQuery.Parse($"x{word[1..]}:value")).IsNull();
            await Assert.That(FileQuery.Parse($"{word[..^1]}x:value")).IsNull();
        }
    }

    /// <summary>Requires all requested flags and other metadata predicates to match.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task MultipleAttributesComposeWithMetadata()
    {
        var item = new FolderItem(SampleName, false, SampleSize, 0) { Attributes = FileAttributes.Hidden | FileAttributes.ReadOnly };
        var both = FileQuery.Parse("attr:hidden attr:readonly size:42")!;
        var missing = FileQuery.Parse("attr:hidden attr:archive")!;
        var wrongSize = FileQuery.Parse("attr:hidden size:43")!;
        await Assert.That(both.Matches(Path, item, static () => false, CancellationToken.None)).IsTrue();
        await Assert.That(missing.Matches(Path, item, static () => false, CancellationToken.None)).IsFalse();
        await Assert.That(wrongSize.Matches(Path, item, static () => false, CancellationToken.None)).IsFalse();
    }

    /// <summary>Invalid operands and missing metadata fail safely.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task InvalidAndMissingAttributesDoNotMatch()
    {
        var item = new FolderItem(SampleName, false, SampleSize, 0) { Attributes = FileAttributes.Hidden };
        await Assert.That(FileQuery.Parse("attr:")!.Matches(Path, item, static () => false, CancellationToken.None)).IsFalse();
        await Assert.That(FileQuery.Parse("attr:unknown")!.Matches(Path, item, static () => false, CancellationToken.None)).IsFalse();
        await Assert.That(FileQuery.Parse("attr:hidden")!.Matches("\0", null, static () => false, CancellationToken.None)).IsFalse();
    }

    /// <summary>Does not evaluate file size for an offline placeholder.</summary>
    /// <returns>The asynchronous assertion.</returns>
    [Test]
    public async Task OfflineSizeComparisonFailsSafely()
    {
        var item = new FolderItem(SampleName, false, SampleSize, 0) { Attributes = FileAttributes.Offline };
        await Assert.That(FileQuery.Parse("attr:offline content:example")!.Matches(Path, item, static () => false, CancellationToken.None)).IsFalse();
        await Assert.That(FileQuery.Parse("attr:offline size:42")!.Matches(Path, item, static () => false, CancellationToken.None)).IsFalse();
    }
}
