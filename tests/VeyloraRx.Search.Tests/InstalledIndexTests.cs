// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Search.Tests;

/// <summary>Verifies package refresh with no file-based roots configured.</summary>
public sealed class InstalledIndexTests
{
    /// <summary>Replaces removed packages on manual repair and keeps the previous immutable generation usable.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task RepairsInstalledInventory()
    {
        const int Second = 2;
        var calls = 0;
        IReadOnlyList<SearchResult> Discover(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            calls++;
            return [new($"Name{calls}", $"App{calls}", SearchResultKind.Application)];
        }

        using var monitor = new SearchIndexMonitor(
            new() { FileRoots = [], ApplicationRoots = [], InstalledApplications = Discover },
            static () => { });
        var original = monitor.Refresh(CancellationToken.None);
        await Assert.That(ReferenceEquals(original, monitor.Refresh(CancellationToken.None))).IsTrue();
        await Assert.That(calls).IsEqualTo(1);
        var updated = monitor.Repair(CancellationToken.None);
        await Assert.That(calls).IsEqualTo(Second);
        await Assert.That(updated.Count).IsEqualTo(1);
        await Assert.That(updated.Search("Name2", 1, false, CancellationToken.None)[0].Target).IsEqualTo("App2");
        await Assert.That(original.Search("Name1", 1, false, CancellationToken.None)[0].Target).IsEqualTo("App1");
    }
}
