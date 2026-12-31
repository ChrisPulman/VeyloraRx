// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Search.Tests;

/// <summary>Exercises cooperative cancellation within the ranking loop.</summary>
public sealed class QueryGenerationTests
{
    /// <summary>Discards partial winners if the next block observes a replacement query.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task StopsMidScan()
    {
        const int Total = 600;
        const int SecondBlock = 2;
        var apps = new SearchResult[Total];
        for (var i = 0; i < apps.Length; i++)
        {
            apps[i] = new($"Tool {i}", $"tool-{i}", SearchResultKind.Application);
        }

        var index = SearchIndex.Build(new() { FileRoots = [], ApplicationRoots = [], AdditionalApplications = apps });
        var checks = 0;
        var incomplete = index.Search(
            "599",
            1,
            false,
            () =>
            {
                checks++;
                return checks == SecondBlock;
            },
            CancellationToken.None);
        await Assert.That(incomplete.Count).IsEqualTo(0);
        await Assert.That(checks).IsEqualTo(SecondBlock);
        await Assert.That(index.Search("599", 1, false, static () => false, CancellationToken.None)[0].Title).IsEqualTo("Tool 599");
    }
}
