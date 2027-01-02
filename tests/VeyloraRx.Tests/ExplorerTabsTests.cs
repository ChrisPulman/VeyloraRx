// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Tests;

/// <summary>Checks bounded independent explorer tab histories.</summary>
public sealed class ExplorerTabsTests
{
    /// <summary>First path for history operations.</summary>
    private const string FirstPath = @"C:\one";

    /// <summary>Second location for relative state tests.</summary>
    private const string SecondPath = "second";

    /// <summary>Queries belong to a tab and reset only on navigation to a location.</summary>
    /// <returns>History and filter assertions.</returns>
    [Test]
    public async Task RestoresIndependentSearchText()
    {
        const string Query = "ext:txt report";
        const string Other = "folder";
        var tabs = new ExplorerTabs { Filter = Query };
        await Assert.That(tabs.Duplicate()).IsTrue();
        await Assert.That(tabs.Filter).IsEqualTo(Query);
        tabs.Filter = Other;
        await Assert.That(tabs.Close()).IsTrue();
        await Assert.That(tabs.Filter).IsEqualTo(Query);
        await Assert.That(tabs.Reopen()).IsTrue();
        await Assert.That(tabs.Filter).IsEqualTo(Other);
        tabs.Visit(FirstPath);
        await Assert.That(tabs.Filter).IsEmpty();
        tabs.Filter = Other;
        await Assert.That(tabs.Back()).IsTrue();
        await Assert.That(tabs.Filter).IsEmpty();
        tabs.Filter = Other;
        await Assert.That(tabs.Forward()).IsTrue();
        await Assert.That(tabs.Filter).IsEmpty();
        await Assert.That(tabs.Select(0)).IsTrue();
        await Assert.That(tabs.Filter).IsEqualTo(Query);
        await Assert.That(tabs.Add()).IsTrue();
        await Assert.That(tabs.Filter).IsEmpty();
    }

    /// <summary>Verifies an adjacent copy preserves the cursor without sharing mutations.</summary>
    /// <returns>History assertions.</returns>
    [Test]
    public async Task DuplicateHasIndependentHistory()
    {
        var tabs = new ExplorerTabs();
        tabs.Visit(FirstPath);
        tabs.Visit(SecondPath);
        await Assert.That(tabs.Back()).IsTrue();
        await Assert.That(tabs.Duplicate()).IsTrue();
        await Assert.That(tabs.Selected).IsEqualTo(1);
        await Assert.That(tabs.Path).IsEqualTo(FirstPath);
        await Assert.That(tabs.CanForward).IsTrue();
        tabs.Visit("replacement");
        await Assert.That(tabs.Select(0)).IsTrue();
        await Assert.That(tabs.Forward()).IsTrue();
        await Assert.That(tabs.Path).IsEqualTo(SecondPath);
        await Assert.That(tabs[1]).IsEqualTo("replacement");
        while (tabs.Count < ExplorerTabs.TabLimit)
        {
            _ = tabs.Add();
        }

        await Assert.That(tabs.Duplicate()).IsFalse();
        await Assert.That(tabs.Count).IsEqualTo(ExplorerTabs.TabLimit);
    }

    /// <summary>Checks navigation, duplicate visits and replacement of forward history.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task HistoryNavigatesAndDropsForwardLocations()
    {
        var tabs = new ExplorerTabs();
        await Assert.That(tabs.Path).IsEqualTo(string.Empty);
        await Assert.That(tabs[0]).IsEqualTo(string.Empty);
        await Assert.That(tabs.Count).IsEqualTo(1);
        await Assert.That(tabs.Selected).IsEqualTo(0);
        await Assert.That(tabs.CanBack).IsFalse();
        await Assert.That(tabs.CanForward).IsFalse();
        await Assert.That(tabs.Back()).IsFalse();
        await Assert.That(tabs.Forward()).IsFalse();
        tabs.Visit(FirstPath);
        tabs.Visit("c:\\ONE");
        tabs.Visit("C:\\two");
        await Assert.That(tabs.CanBack).IsTrue();
        await Assert.That(tabs.Back()).IsTrue();
        await Assert.That(tabs.Path).IsEqualTo(FirstPath);
        await Assert.That(tabs.CanForward).IsTrue();
        tabs.Visit("C:\\ONE");
        await Assert.That(tabs.CanForward).IsTrue();
        await Assert.That(tabs.Forward()).IsTrue();
        await Assert.That(tabs.Path).IsEqualTo("C:\\two");
        await Assert.That(tabs.Back()).IsTrue();
        tabs.Visit("C:\\three");
        await Assert.That(tabs.CanForward).IsFalse();
        await Assert.That(tabs.Back()).IsTrue();
        await Assert.That(tabs.Path).IsEqualTo(FirstPath);
        await Assert.That(tabs.Back()).IsTrue();
        await Assert.That(tabs.Path).IsEqualTo(string.Empty);
        await Assert.That(tabs.Back()).IsFalse();
    }

    /// <summary>Checks that the oldest locations are evicted at the history limit.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task HistoryRetainsOnlyTheLatestLocations()
    {
        const int Limit = 32;
        var tabs = new ExplorerTabs();
        for (var index = 1; index <= Limit + 1; index++)
        {
            tabs.Visit(index.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        for (var index = 0; index < Limit - 1; index++)
        {
            await Assert.That(tabs.Back()).IsTrue();
        }

        await Assert.That(tabs.Path).IsEqualTo("2");
        await Assert.That(tabs.Back()).IsFalse();
        await Assert.That(tabs.Forward()).IsTrue();
        await Assert.That(tabs.Path).IsEqualTo("3");
    }

    /// <summary>Restores the open position and both sides of a history without duplicating it.</summary>
    /// <returns>History assertions.</returns>
    [Test]
    public async Task ClosedTabRestoresItsCursor()
    {
        var tabs = new ExplorerTabs();
        tabs.Visit(FirstPath);
        tabs.Visit(SecondPath);
        _ = tabs.Back();
        _ = tabs.Add();
        _ = tabs.Select(0);
        _ = tabs.Close();
        await Assert.That(tabs.Reopen()).IsTrue();
        await Assert.That(tabs.Selected).IsEqualTo(0);
        await Assert.That(tabs.Path).IsEqualTo(FirstPath);
        await Assert.That(tabs.CanBack).IsTrue();
        await Assert.That(tabs.Forward()).IsTrue();
        await Assert.That(tabs.Path).IsEqualTo(SecondPath);
        await Assert.That(tabs.Reopen()).IsFalse();
    }

    /// <summary>Bounds closed histories and keeps the most recent ones when the strip fills.</summary>
    /// <returns>Capacity assertions.</returns>
    [Test]
    public async Task ClosedTabStackIsBounded()
    {
        var tabs = new ExplorerTabs();
        for (var index = 0; index <= ExplorerTabs.TabLimit; index++)
        {
            _ = tabs.Add();
            tabs.Visit(index.ToString(System.Globalization.CultureInfo.InvariantCulture));
            _ = tabs.Close();
        }

        for (var index = ExplorerTabs.TabLimit; index > 1; index--)
        {
            await Assert.That(tabs.Reopen()).IsTrue();
            await Assert.That(tabs.Path).IsEqualTo(index.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        await Assert.That(tabs.Reopen()).IsFalse();
        await Assert.That(tabs.Count).IsEqualTo(ExplorerTabs.TabLimit);
    }

    /// <summary>Checks tab bounds, selection, closure and independent history.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task TabsRemainIndependentAndBounded()
    {
        const int Limit = 8;
        var tabs = new ExplorerTabs();
        await Assert.That(tabs.Close()).IsFalse();
        await Assert.That(tabs.Select(-1)).IsFalse();
        await Assert.That(tabs.Select(1)).IsFalse();
        await Assert.That(tabs.Select(0)).IsFalse();
        tabs.Visit("first");
        await Assert.That(tabs.Add()).IsTrue();
        await Assert.That(tabs.Selected).IsEqualTo(1);
        await Assert.That(tabs.Path).IsEqualTo(string.Empty);
        tabs.Visit(SecondPath);
        await Assert.That(tabs.Select(0)).IsTrue();
        await Assert.That(tabs.Path).IsEqualTo("first");
        await Assert.That(tabs[1]).IsEqualTo(SecondPath);
        await Assert.That(tabs.CanBack).IsTrue();
        await Assert.That(tabs.Close()).IsTrue();
        await Assert.That(tabs.Selected).IsEqualTo(0);
        await Assert.That(tabs.Path).IsEqualTo(SecondPath);
        await Assert.That(tabs.Back()).IsTrue();
        await Assert.That(tabs.Path).IsEqualTo(string.Empty);
        for (var index = 1; index < Limit; index++)
        {
            await Assert.That(tabs.Add()).IsTrue();
        }

        await Assert.That(tabs.Count).IsEqualTo(Limit);
        await Assert.That(tabs.Add()).IsFalse();
        await Assert.That(tabs.Reopen()).IsFalse();
        await Assert.That(tabs.Selected).IsEqualTo(Limit - 1);
        await Assert.That(tabs.Close()).IsTrue();
        await Assert.That(tabs.Selected).IsEqualTo(tabs.Count - 1);
        await Assert.That(tabs.Count).IsEqualTo(Limit - 1);
    }
}
