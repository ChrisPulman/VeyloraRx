// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Search;

namespace VeyloraRx.Tests;

/// <summary>Exercises overlapping drive ranking buffers with synthetic filenames.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Matches both synthetic filenames.</summary>
    private const string BufferQuery = "needle";

    /// <summary>Nested queries must keep their own local rows, results and deduplication set.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task NestedDriveSearchKeepsEachResultIsolated()
    {
        const int Depth = 6;
        const int ExpectedRows = 3;
        using var root = new SessionRoot();
        string[] paths = [Path.Join(root.Path, "needle-one.txt"), Path.Join(root.Path, "needle-two.txt")];
        var catalog = new DriveCatalog(root.Path) { Files = (_, _) => paths, Serial = static _ => 0 };
        await catalog.RefreshAsync([root.Path], false, static () => { }, CancellationToken.None);
        var results = new List<(string Local, IReadOnlyList<SearchResult> Rows)>();

        void SearchAt(int level)
        {
            var localPath = Path.Join(root.Path, $"local-{level}.txt");
            var local = new SearchResult($"local-{level}", localPath, SearchResultKind.File);
            var duplicate = new SearchResult("duplicate", paths[0], SearchResultKind.File);
            var called = false;
            bool Nest()
            {
                if (!called && level > 0)
                {
                    called = true;
                    SearchAt(level - 1);
                }

                return false;
            }

            var found = catalog.Search(BufferQuery, [local, duplicate, duplicate], Nest, CancellationToken.None);
            results.Add((localPath, found));
        }

        SearchAt(Depth);
        await Assert.That(results.Count).IsEqualTo(Depth + 1);
        foreach (var (local, rows) in results)
        {
            await Assert.That(rows.Count).IsEqualTo(ExpectedRows);
            await Assert.That(rows[0].Target).IsEqualTo(local);
            await Assert.That(rows[1].Target).IsEqualTo(paths[0]);
            await Assert.That(rows[2].Target).IsEqualTo(paths[1]);
        }
    }

    /// <summary>Cancelled or failed searches must release scratch state before the next query.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task InterruptedDriveSearchLeavesNoResultsBehind()
    {
        using var root = new SessionRoot();
        string[] paths = [Path.Join(root.Path, "needle-one.txt"), Path.Join(root.Path, "needle-two.txt")];
        var catalog = new DriveCatalog(root.Path) { Files = (_, _) => paths, Serial = static _ => 0 };
        await catalog.RefreshAsync([root.Path], false, static () => { }, CancellationToken.None);
        var stale = new SearchResult("stale", Path.Join(root.Path, "stale.txt"), SearchResultKind.File);
        using var cancellation = new CancellationTokenSource();
        bool CancelInFlight()
        {
            cancellation.Cancel();
            return false;
        }

        await Assert.That(() => catalog.Search(BufferQuery, [stale], CancelInFlight, cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(() => catalog.Search(BufferQuery, [stale], static () => throw new InvalidOperationException(), CancellationToken.None))
            .Throws<InvalidOperationException>();
        var found = catalog.Search(BufferQuery, [], static () => false, CancellationToken.None);
        await Assert.That(found.Count).IsEqualTo(paths.Length);
        await Assert.That(found[0].Target).IsEqualTo(paths[0]);
        await Assert.That(found[1].Target).IsEqualTo(paths[1]);
    }
}
