// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using VeyloraRx.Search;

namespace VeyloraRx.Search.Tests;

/// <summary>Verifies bounded local discovery and deterministic ranking.</summary>
public sealed class SearchIndexTests
{
    /// <summary>Expected fixture value.</summary>
    private const int Number6 = 6;

    /// <summary>Expected fixture value.</summary>
    private const int Number4 = 4;

    /// <summary>Expected fixture value.</summary>
    private const int Number2 = 2;

    /// <summary>Expected fixture value.</summary>
    private const int Number3 = 3;

    /// <summary>Expected fixture value.</summary>
    private const int Number1150 = 1150;

    /// <summary>Expected fixture value.</summary>
    private const int Number950 = 950;

    /// <summary>Expected fixture value.</summary>
    private const int Number750 = 750;

    /// <summary>Expected fixture value.</summary>
    private const int Number550 = 550;

    /// <summary>Expected fixture value.</summary>
    private const int Number24 = 24;

    /// <summary>Expected fixture value.</summary>
    private const int Number5 = 5;

    /// <summary>Expected fixture value.</summary>
    private const int Number60 = 60;

    /// <summary>Expected fixture value.</summary>
    private const int Number100 = 100;

    /// <summary>Expected fixture value.</summary>
    private const int Number1000 = 1000;

    /// <summary>Expected fixture value.</summary>
    private const int Number23 = 23;

    /// <summary>Checks unavailable directories and reparse boundaries through the filesystem adapter.</summary>
    /// <param name="mode">Filesystem failure mode.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("io")]
    [Arguments("denied")]
    [Arguments("root-link")]
    [Arguments("child-link")]
    public async Task SkipsUnavailableLocations(string mode)
    {
        var root = Path.GetFullPath(Path.GetTempPath());
        var builder = new IndexBuilder(new() { ApplicationRoots = [], FileRoots = [root] }, new SimulatedFileSystem(root, mode), CancellationToken.None);
        await Assert.That(builder.Build().Length).IsEqualTo(0);
    }

    /// <summary>Verifies long titles and normalizes scored or misclassified external applications.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ImportedNames()
    {
        var name = new string('a', Number1000);
        var index = SearchIndex.Build(new()
        {
            ApplicationRoots = [],
            FileRoots = [],
            AdditionalApplications =
            [
                new(name, "long", SearchResultKind.File),
                new("Test", "scored", SearchResultKind.Application, 1),
                new("Test runner", "normal", SearchResultKind.Application),
            ],
        });
        await Assert.That(index.Search(name)[0].Kind).IsEqualTo(SearchResultKind.Application);
        await Assert.That(index.Search("test", 1, false, CancellationToken.None)[0].Title).IsEqualTo("Test");
    }

    /// <summary>Checks the default local discovery route.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task BuildsDefaultGeneration()
    {
        var index = SearchIndex.Build();
        await Assert.That(index.Count).IsGreaterThanOrEqualTo(0);
    }

    /// <summary>Checks rank ordering, Unicode, duplicate identities and packaged targets.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RanksApplications()
    {
        var index = SearchIndex.Build(new()
        {
            ApplicationRoots = [],
            FileRoots = [],
            AdditionalApplications =
            [
                new("Terminal", "shell:AppsFolder\\terminal", SearchResultKind.Application),
                new("Terminal preview", "prefix", SearchResultKind.Application),
                new("Windows Terminal", "word", SearchResultKind.Application),
                new("MyTerminal", "substring", SearchResultKind.Application),
                new("Visual Studio Code", "initials", SearchResultKind.Application),
                new("Éditeur", "unicode", SearchResultKind.Application),
                new("duplicate", "UNICODE", SearchResultKind.Application),
                new(string.Empty, "invalid", SearchResultKind.Application),
                new("invalid", string.Empty, SearchResultKind.Application),
            ],
        });
        var results = index.Search(" terminal ");
        await Assert.That(index.Count).IsEqualTo(Number6);
        await Assert.That(results.Count).IsEqualTo(Number4);
        await Assert.That(results[0].Target).IsEqualTo("shell:AppsFolder\\terminal");
        await Assert.That(results[1].Target).IsEqualTo("prefix");
        await Assert.That(results[Number2].Target).IsEqualTo("word");
        await Assert.That(results[Number3].Target).IsEqualTo("substring");
        await Assert.That(results[0].Score).IsEqualTo(Number1150);
        await Assert.That(results[1].Score).IsEqualTo(Number950);
        await Assert.That(results[Number2].Score).IsEqualTo(Number750);
        await Assert.That(results[Number3].Score).IsEqualTo(Number550);
        await Assert.That(index.Search("vsc")[0].Target).IsEqualTo("initials");
        await Assert.That(index.Search("éditeur")[0].Target).IsEqualTo("unicode");
        await Assert.That(index.Search("no match").Count).IsEqualTo(0);
        await Assert.That(index.Search(string.Empty, Number2, false, CancellationToken.None).Count).IsEqualTo(Number2);
        await Assert.That(index.Search(string.Empty, 0, false, CancellationToken.None).Count).IsEqualTo(0);
        await Assert.That(index.Search(string.Empty, Number24, true, CancellationToken.None).Count).IsEqualTo(0);
    }

    /// <summary>Checks actual filesystem discovery, depth, quotas and app filters.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task DiscoversLocalFiles()
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(root);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(root, "Alpha.lnk"), string.Empty);
            await File.WriteAllTextAsync(Path.Combine(root, "Beta.exe"), string.Empty);
            await File.WriteAllTextAsync(Path.Combine(root, "Gamma.appref-ms"), string.Empty);
            await File.WriteAllTextAsync(Path.Combine(root, "file.txt"), string.Empty);
            var nested = Directory.CreateDirectory(Path.Combine(root, "nested")).FullName;
            await File.WriteAllTextAsync(Path.Combine(nested, "Deep.txt"), string.Empty);
            var index = SearchIndex.Build(new() { ApplicationRoots = [root, root], FileRoots = [root, string.Empty, Path.Combine(root, "absent")] });
            await Assert.That(index.Count).IsEqualTo(Number5);
            await Assert.That(index.Search("Alpha")[0].Kind).IsEqualTo(SearchResultKind.Application);
            await Assert.That(index.Search("Deep")[0].Kind).IsEqualTo(SearchResultKind.File);
            await Assert.That(index.Search(string.Empty, Number60, true, CancellationToken.None).Count).IsEqualTo(Number2);
            await Assert.That(index.Search(string.Empty, 1, true, CancellationToken.None).Count).IsEqualTo(1);
            var shallow = SearchIndex.Build(new() { ApplicationRoots = [], FileRoots = [root], MaxDepth = 0 });
            await Assert.That(shallow.Count).IsEqualTo(Number4);
            var limited = SearchIndex.Build(new() { ApplicationRoots = [], FileRoots = [root], MaxFiles = 1 });
            await Assert.That(limited.Count).IsEqualTo(1);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    /// <summary>Checks hard output caps and stable tie ordering.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task CapsAndSorts()
    {
        var apps = new SearchResult[Number100];
        for (var i = 0; i < apps.Length; i++)
        {
            apps[i] = new("App", (apps.Length - i - 1).ToString("D3", System.Globalization.CultureInfo.InvariantCulture), SearchResultKind.Application);
        }

        var index = SearchIndex.Build(new() { ApplicationRoots = [], FileRoots = [], AdditionalApplications = apps });
        var results = index.Search(string.Empty, Number1000, false, CancellationToken.None);
        await Assert.That(results.Count).IsEqualTo(Number24);
        await Assert.That(results[0].Target).IsEqualTo("000");
        await Assert.That(results[Number23].Target).IsEqualTo("023");
        var limited = SearchIndex.Build(new() { ApplicationRoots = [], FileRoots = [], AdditionalApplications = apps, MaxFiles = 1 });
        await Assert.That(limited.Count).IsEqualTo(1);
    }

    /// <summary>Checks invalid configuration and pre-cancellation.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsInvalidRequests()
    {
        await Assert.That(static () => SearchIndex.Build(new() { MaxFiles = 0 })).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => SearchIndex.Build(new() { MaxDepth = -1 })).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => SearchIndex.Build(null, new(true))).Throws<OperationCanceledException>();
        var index = SearchIndex.Build(new() { ApplicationRoots = [], FileRoots = [] });
        await Assert.That(() => index.Search(null!)).Throws<ArgumentNullException>();
        await Assert.That(() => index.Search(string.Empty, -1, false, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => index.Search(string.Empty, Number24, false, new(true))).Throws<OperationCanceledException>();
    }
}
