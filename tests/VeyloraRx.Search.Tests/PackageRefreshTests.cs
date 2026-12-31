// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Search.Tests;

/// <summary>Verifies isolated provider updates retain file results and respect the global inventory budget.</summary>
public sealed class PackageRefreshTests
{
    /// <summary>Namespace reserved by the injected provider.</summary>
    private const string Prefix = "example:";

    /// <summary>Identity reused during a rename.</summary>
    private const string FirstTarget = "example:1";

    /// <summary>Reusable local entries that sort on both sides of the provider inventory.</summary>
    private static readonly SearchResult[] Local = [App("A", "one"), App("An editor", "two")];

    /// <summary>Verifies add, replacement, unchanged, removal and an empty provider.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task MergeIsStable()
    {
        SearchResult[] packages = [App("Old", FirstTarget)];
        var options = new SearchIndexOptions { FileRoots = [], ApplicationRoots = [], AdditionalApplications = Local, InstalledApplications = _ => packages };
        using var monitor = new SearchIndexMonitor(options, static () => { });
        var initial = monitor.RefreshApplications(Prefix, default);
        await Assert.That(monitor.RefreshApplications(Prefix, default)).IsSameReferenceAs(initial);
        packages = [App("New", FirstTarget), App("Another package", "example:2")];
        var next = monitor.RefreshApplications(Prefix, default);
        await Assert.That(next.Count).IsEqualTo(Local.Length + packages.Length);
        await Assert.That(next.Search("Old").Count).IsEqualTo(0);
        await Assert.That(next.Search("new")[0].Target).IsEqualTo(FirstTarget);
        await Assert.That(next.Search("editor")[0].Target).IsEqualTo("two");
        await Assert.That(initial.Search("Old")[0].Target).IsEqualTo(FirstTarget);
        packages = [];
        await Assert.That(monitor.RefreshApplications(Prefix, default).Count).IsEqualTo(Local.Length);
        packages = [App("More", "example:3")];
        await Assert.That(monitor.RefreshApplications(Prefix, default).Count).IsEqualTo(Local.Length + 1);
        await Assert.That(monitor.Current.Search("More")[0].Title).IsEqualTo("More");
    }

    /// <summary>Checks the complete rebuild path when the merged inventory would exceed a bound.</summary>
    /// <param name="count">Maximum records.</param>
    /// <param name="bytes">Inventory budget.</param>
    /// <param name="target">Provider identifier.</param>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    [Arguments(2, 4096, FirstTarget)]
    [Arguments(10, 650, FirstTarget)]
    [Arguments(10, 4096, "outside")]
    public async Task RebuildWhenNecessary(int count, int bytes, string target)
    {
        var calls = 0;
        var options = new SearchIndexOptions
        {
            ApplicationRoots = [],
            FileRoots = [],
            AdditionalApplications = Local,
            InstalledApplications = _ =>
            {
                calls++;
                return calls == 1 ? [] : [App("Photos", target)];
            },
            MaxFiles = count,
            MaxInventoryBytes = bytes,
        };
        using var monitor = new SearchIndexMonitor(options, static () => { });
        _ = monitor.Refresh(default);
        var updated = monitor.RefreshApplications(Prefix, default);
        const int ExpectedCalls = 3;
        await Assert.That(calls).IsEqualTo(ExpectedCalls);
        await Assert.That(updated.Count).IsEqualTo(target == "outside" ? ExpectedCalls : Local.Length);
    }

    /// <summary>Verifies a missing provider leaves the current generation untouched.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task MissingProvider()
    {
        using var monitor = new SearchIndexMonitor(new() { ApplicationRoots = [], FileRoots = [] }, static () => { });
        var current = monitor.Refresh(default);
        await Assert.That(monitor.RefreshApplications(Prefix, default)).IsSameReferenceAs(current);
    }

    /// <summary>Creates a stable application record.</summary>
    /// <param name="name">Display name.</param>
    /// <param name="target">Target identity.</param>
    /// <returns>Test entry.</returns>
    private static SearchResult App(string name, string target) => new(name, target, SearchResultKind.Application);
}
