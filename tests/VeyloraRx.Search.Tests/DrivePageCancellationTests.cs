// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Search.Tests;

/// <summary>Verifies that superseded searches stop before walking unrelated packed names.</summary>
public sealed class DrivePageCancellationTests
{
    /// <summary>A filename fragment absent from every fixture.</summary>
    private const string Missing = "missing";

    /// <summary>Rejects an expired query before a fast filter miss or a full result buffer.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task CancelledSearchRejectsBeforeScanning()
    {
        var page = DrivePage.Create([@"C:\Drive\alpha.txt"]);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var matches = new List<string>();
        await Assert.That(() => page.Search(Missing, matches, 0, null, null, cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(() => page.Visit(Missing, static (_, _) => true, cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(matches.Count).IsEqualTo(0);
    }

    /// <summary>Checks cancellation after a visit even when all subsequent names are misses.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task CancellationStopsBeforeNonMatchingEntries()
    {
        var page = DrivePage.Create([@"C:\Drive\needle.txt", @"C:\Drive\other.txt"]);
        using var cancellation = new CancellationTokenSource();
        var visited = 0;
        Func<ReadOnlySpan<char>, ReadOnlySpan<char>, bool> visit = (_, _) =>
        {
            visited++;
            cancellation.Cancel();
            return true;
        };
        await Assert.That(() => page.Visit("needle", visit, cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(visited).IsEqualTo(1);
    }

    /// <summary>Preserves zero allocation misses when a live cancellation token is supplied.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task CancellableMissesAllocateNoMemory()
    {
        const int Iterations = 1024;
        var page = DrivePage.Create([@"C:\Drive\other.txt"]);
        using var cancellation = new CancellationTokenSource();
        var token = cancellation.Token;
        var matches = new List<string>();
        Func<ReadOnlySpan<char>, ReadOnlySpan<char>, bool> visit = static (_, _) => true;
        page.Search(Missing, matches, 1, null, null, token);
        page.Visit(Missing, visit, token);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var index = 0; index < Iterations; index++)
        {
            page.Search(Missing, matches, 1, null, null, token);
            page.Visit(Missing, visit, token);
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        await Assert.That(allocated).IsEqualTo(0L);
        await Assert.That(matches.Count).IsEqualTo(0);
    }
}
