// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Shelf;

namespace VeyloraRx.Tests;

/// <summary>Checks folder query results and allocations on existing snapshot metadata.</summary>
public sealed class FolderQueryPerformanceTests
{
    /// <summary>Checks repeated metadata filtering without allocating paths.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task WarmFolderQueryUsesNoManagedAllocations()
    {
        const int Iterations = 1024;
        const long Size = 10;
        const string Directory = @"C:\Projects\Folder";
        var item = new FolderItem("report.txt", false, Size, 0) { Attributes = FileAttributes.Archive };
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
        var item = new FolderItem("report.txt", false, 0, 0);
        var token = CancellationToken.None;
        await Assert.That(FileQuery.Parse(@"path:Folder\report")!.MatchesFolder(Directory, item, token)).IsTrue();
        await Assert.That(FileQuery.Parse(@"path:Folder\missing")!.MatchesFolder(Directory, item, token)).IsFalse();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(() => FileQuery.Parse("ext:txt")!.MatchesFolder(Directory, item, cancellation.Token)).Throws<OperationCanceledException>();
    }
}
