// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Shelf;

namespace VeyloraRx.Tests;

/// <summary>Checks folder query results and allocations on existing snapshot metadata.</summary>
public sealed class FolderQueryPerformanceTests
{
    /// <summary>Snapshot file used by these queries.</summary>
    private const string ReportName = "report.txt";

    /// <summary>Checks repeated metadata filtering without allocating paths.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task WarmFolderQueryUsesNoManagedAllocations()
    {
        const int Iterations = 1024;
        const long Size = 10;
        const string Directory = @"C:\Projects\Folder";
        var item = new FolderItem(ReportName, false, Size, 0) { Attributes = FileAttributes.Archive };
        var query = FileQuery.Parse("ext:txt size:>1 attr:archive")!;
        var token = CancellationToken.None;

        await Assert.That(query.MatchesFolder(Directory, item, token)).IsTrue();
        var matching = true;
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < Iterations; i++)
        {
            matching &= query.MatchesFolder(Directory, item, token);
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        await Assert.That(matching).IsTrue();
        await Assert.That(allocated).IsEqualTo(0L);
    }

    /// <summary>Matches path text spanning the folder separator and checks cancellation.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task FolderPathSpanningNameAndCancellation()
    {
        const string Directory = @"C:\Projects\Folder";
        var item = new FolderItem(ReportName, false, 0, 0);
        var token = CancellationToken.None;
        await Assert.That(FileQuery.Parse(@"path:Folder\report")!.MatchesFolder(Directory, item, token)).IsTrue();
        await Assert.That(FileQuery.Parse(@"path:Folder\missing")!.MatchesFolder(Directory, item, token)).IsFalse();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(() => FileQuery.Parse("ext:txt")!.MatchesFolder(Directory, item, cancellation.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Checks path literals across the directory and name boundary without allocating.</summary>
    /// <param name="longPath">Whether the synthetic directory exceeds the stack buffer length.</param>
    /// <param name="trailingSeparators">Whether the directory ends in mixed separators.</param>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task WarmFolderPathLiteralsUseNoManagedAllocations(bool longPath, bool trailingSeparators)
    {
        const int Iterations = 1024;
        const int LongPathCharacters = 600;
        const string Prefix = @"C:\Projects\";
        var padding = longPath ? $@"{new string('x', LongPathCharacters)}\" : string.Empty;
        var directory = $"{Prefix}{padding}Folder";
        var separator = trailingSeparators ? @"\/" : @"\";
        if (trailingSeparators)
        {
            directory += separator;
        }

        var item = new FolderItem(ReportName, false, 0, 0);
        var matchingQuery = FileQuery.Parse($@"path:Projects path:Folder{separator}report ext:txt")!;
        var missingQuery = FileQuery.Parse($@"path:Projects path:Folder{separator}missing ext:txt")!;
        var token = CancellationToken.None;
        await Assert.That(matchingQuery.MatchesFolder(directory, item, token)).IsTrue();
        await Assert.That(missingQuery.MatchesFolder(directory, item, token)).IsFalse();

        var matching = true;
        var missing = false;
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < Iterations; i++)
        {
            matching &= matchingQuery.MatchesFolder(directory, item, token);
            missing |= missingQuery.MatchesFolder(directory, item, token);
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        await Assert.That(matching).IsTrue();
        await Assert.That(missing).IsFalse();
        await Assert.That(allocated).IsEqualTo(0L);
    }

    /// <summary>Checks that rejected content candidates do not allocate a full path.</summary>
    /// <param name="expression">Content query and failing cheap predicate.</param>
    /// <param name="isDirectory">Whether the synthetic item is a directory.</param>
    /// <param name="attributes">Synthetic file attributes.</param>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    [Arguments("path:Projects name:missing content:needle", false, FileAttributes.Archive)]
    [Arguments("path:missing content:needle", false, FileAttributes.Archive)]
    [Arguments("path:Projects size:>10 content:needle", false, FileAttributes.Archive)]
    [Arguments("path:Projects attr:hidden content:needle", false, FileAttributes.Archive)]
    [Arguments("path:Projects size:>0 content:needle", true, FileAttributes.Directory)]
    [Arguments("path:Projects attr:offline content:needle", false, FileAttributes.Offline)]
    [Arguments("path:Projects attr:reparse content:needle", false, FileAttributes.ReparsePoint)]
    public async Task WarmRejectedContentCandidatesUseNoManagedAllocations(string expression, bool isDirectory, FileAttributes attributes)
    {
        const int Iterations = 1024;
        const long Size = 10;
        const string Directory = @"C:\Projects\Folder";
        var item = new FolderItem(ReportName, isDirectory, Size, 0) { Attributes = attributes };
        var query = FileQuery.Parse(expression)!;
        var token = CancellationToken.None;
        await Assert.That(query.MatchesFolder(Directory, item, token)).IsFalse();

        var matching = false;
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < Iterations; i++)
        {
            matching |= query.MatchesFolder(Directory, item, token);
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        await Assert.That(matching).IsFalse();
        await Assert.That(allocated).IsEqualTo(0L);
    }
}
