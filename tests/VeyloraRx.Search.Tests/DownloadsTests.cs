// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Search.Tests;

/// <summary>Checks the current Windows location without creating folders.</summary>
public sealed class DownloadsTests
{
    /// <summary>Uses the registered Downloads location in the default search roots.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task UsesKnownLocation()
    {
        var location = SearchIndexOptions.DownloadsPath;
        await Assert.That(Path.IsPathFullyQualified(location)).IsTrue();
        await Assert.That(new SearchIndexOptions().FileRoots).Contains(location);
        await Assert.That(SearchIndexOptions.KnownFolder(Guid.Empty)).IsEmpty();
    }
}
