// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace VeyloraRx.Search.Tests;

/// <summary>Verifies that prepared scans preserve ordinal case and ranking semantics.</summary>
public sealed class SearchEquivalenceTests
{
    /// <summary>Checks invariant casing edge cases against the platform ordinal comparison.</summary>
    /// <param name="title">Indexed name.</param>
    /// <param name="query">Query.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("ſervice", "service")]
    [Arguments("service", "ſervice")]
    [Arguments("ſervice", "ſERVICE")]
    [Arguments("σς", "ΣΣ")]
    [Arguments("Éditeur", "éditeur")]
    [Arguments("𐐨", "𐐀")]
    [Arguments("İ", "i")]
    [Arguments("ı", "i")]
    [Arguments("K", "k")]
    [Arguments("ß", "ẞ")]
    [Arguments("資料 計画", "資料")]
    [Arguments("\uD801\uDC28", "\uDC28")]
    [Arguments("\uD801\uDC28", "\uD801")]
    [Arguments("I", "é")]
    [Arguments("Alpha Bravo Charlie", "cab")]
    public async Task PreservesOrdinalCase(string title, string query)
    {
        var index = SearchIndex.Build(new() { ApplicationRoots = [], FileRoots = [], AdditionalApplications = [new(title, "application", SearchResultKind.Application)] });
        var expected = title.Contains(query, StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        await Assert.That(index.Search(query).Count).IsEqualTo(expected);
    }

    /// <summary>Checks displacement and tied winners after build-time stable ordering.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task PreservesDisplacement()
    {
        var index = SearchIndex.Build(new()
        {
            ApplicationRoots = [],
            FileRoots = [],
            AdditionalApplications =
            [
                new("xxneedle", "substring", SearchResultKind.Application),
                new("needle prefix", "prefix-z", SearchResultKind.Application),
                new("needle prefix", "prefix-a", SearchResultKind.Application),
                new("word needle", "word", SearchResultKind.Application),
            ],
        });
        var results = index.Search("needle", 1, false, CancellationToken.None);
        await Assert.That(results.Count).IsEqualTo(1);
        await Assert.That(results[0].Target).IsEqualTo("prefix-a");
    }

    /// <summary>Checks long initial prefixes and rejects later tied substring candidates.</summary>
    /// <param name="title">Indexed title.</param>
    /// <param name="expected">Expected match count.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("-Alpha Bravo Charlie Delta Echo", 1)]
    [Arguments("Alpha Bravo Charlie Delta Foxtrot Echo", 0)]
    [Arguments("Alpha Bravo Charlie Deltae", 0)]
    public async Task LongInitials(string title, int expected)
    {
        var index = SearchIndex.Build(new() { ApplicationRoots = [], FileRoots = [], AdditionalApplications = [new(title, "initials", SearchResultKind.Application)] });
        await Assert.That(index.Search("ABCDE").Count).IsEqualTo(expected);
    }

    /// <summary>Checks a full low-score result set without an early ranking ceiling.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsLaterTiedCandidates()
    {
        var index = SearchIndex.Build(new()
        {
            ApplicationRoots = [],
            FileRoots = [],
            AdditionalApplications =
            [new("aNeedle", "first", SearchResultKind.Application), new("bNeedle", "second", SearchResultKind.Application)],
        });
        await Assert.That(index.Search("needle", 1, false, CancellationToken.None)[0].Target).IsEqualTo("first");
    }
}
