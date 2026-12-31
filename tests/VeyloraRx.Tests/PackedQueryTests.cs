// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Tests;

/// <summary>Checks explicit queries over synthetic packed file paths.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Rejects a full page without allocating one string per path.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task PackedQueryRejectedPage()
    {
        const int Entries = 2048;
        const long AllocationBudget = 16_384;
        const string Term = "path:absent ext:txt";
        var root = Path.GetPathRoot(Environment.SystemDirectory)!;
        var files = new string[Entries];
        for (var index = 0; index < files.Length; index++)
        {
            files[index] = Path.Join(root, "inventory", $"entry{index}.txt");
        }

        var catalog = new DriveCatalog(root) { Files = (_, _) => files, Serial = static _ => 0, Persistent = false };
        var token = CancellationToken.None;
        await catalog.RefreshAsync([root], false, static () => { }, token);
        await Assert.That(catalog.Search("name:entry2047", [], static () => false, token).Count).IsEqualTo(1);
        _ = catalog.Search(Term, [], static () => false, token);
        var before = GC.GetAllocatedBytesForCurrentThread();
        var matches = catalog.Search(Term, [], static () => false, token);
        var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        await Assert.That(matches.Count).IsEqualTo(0);
        await Assert.That(bytes).IsLessThan(AllocationBudget);
    }

    /// <summary>Matches directory and name predicates across the packed path boundary, including long paths.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task PackedQueryPaths()
    {
        var root = Path.GetPathRoot(Environment.SystemDirectory)!;
        const string Boundary = "boundary";
        const int Depth = 45;
        const int StackLimit = 512;
        var normal = Path.Join(root, Boundary, "report.txt");
        var longDirectory = string.Join(Path.DirectorySeparatorChar, Enumerable.Repeat("longdirectory", Depth));
        var longPath = Path.Join(root, longDirectory, Boundary, "longreport.txt");
        var other = Path.Join(root, Boundary, "report.md");
        var catalog = new DriveCatalog(root) { Files = (_, _) => [normal, longPath, other], Serial = static _ => 0, Journal = static (_, _) => null, Persistent = false };
        var token = CancellationToken.None;
        await catalog.RefreshAsync([root], false, static () => { }, token);

        await Assert.That(longPath.Length).IsGreaterThan(StackLimit);
        var boundary = catalog.Search("path:ary\\rep ext:txt", [], static () => false, token);
        await Assert.That(boundary.Count).IsEqualTo(1);
        await Assert.That(boundary[0].Target).IsEqualTo(normal);
        var longBoundary = catalog.Search("path:ary\\longrep ext:txt", [], static () => false, token);
        await Assert.That(longBoundary.Count).IsEqualTo(1);
        await Assert.That(longBoundary[0].Target).IsEqualTo(longPath);
        await Assert.That(catalog.Search("path:absent ext:txt", [], static () => false, token).Count).IsEqualTo(0);
        await Assert.That(catalog.Search("name:report ext:csv", [], static () => false, token).Count).IsEqualTo(0);
        await Assert.That(catalog.Search("ext:txt", [], static () => true, token).Count).IsEqualTo(0);

        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await Assert.That(() => catalog.Search("ext:txt", [], static () => false, cancelled.Token)).Throws<OperationCanceledException>();
    }
}
