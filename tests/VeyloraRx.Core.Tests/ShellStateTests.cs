// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveUI.Primitives;
using VeyloraRx.Core;

namespace VeyloraRx.Core.Tests;

/// <summary>Navigation and provider policy specifications.</summary>
public sealed class ShellStateTests
{
    /// <summary>Number of rows in the wrapping fixture.</summary>
    private const int RowCount = 4;

    /// <summary>Final row in the wrapping fixture.</summary>
    private const int LastRow = 3;

    /// <summary>Middle row in the wrapping fixture.</summary>
    private const int MiddleRow = 2;

    /// <summary>Signals replay state and emit only changes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Navigation()
    {
        using var state = new ShellState();
        var pages = new List<ShellPage>();
        var queries = new List<string>();
        var selections = new List<int>();
        using var pageSubscription = state.Pages.Subscribe(pages.Add);
        using var querySubscription = state.Queries.Subscribe(queries.Add);
        using var selectionSubscription = state.Selections.Subscribe(selections.Add);
        await Assert.That(state.IsOpen).IsFalse();
        state.Open(ShellPage.Search);
        state.Open(ShellPage.Search);
        await Assert.That(state.IsOpen).IsTrue();
        state.SetQuery("term");
        state.SetQuery("term");
        state.Select(LastRow);
        state.Select(LastRow);
        state.Back();
        await Assert.That(state.Page).IsEqualTo(ShellPage.Search);
        await Assert.That(state.Query).IsEqualTo(string.Empty);
        await Assert.That(state.SelectedIndex).IsEqualTo(0);
        state.Back();
        state.Close();
        await Assert.That(string.Join(',', pages)).IsEqualTo("Closed,Search,Closed");
        await Assert.That(string.Join(',', queries)).IsEqualTo(",term,");
        await Assert.That(string.Join(',', selections)).IsEqualTo("0,3,0");
    }

    /// <summary>Selection wraps safely even for extreme deltas.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Selection()
    {
        using var state = new ShellState();
        state.Move(-1, RowCount);
        await Assert.That(state.SelectedIndex).IsEqualTo(LastRow);
        state.Move(1, RowCount);
        await Assert.That(state.SelectedIndex).IsEqualTo(0);
        state.Move(int.MaxValue, RowCount);
        state.Move(int.MaxValue, RowCount);
        await Assert.That(state.SelectedIndex).IsEqualTo(MiddleRow);
        state.Move(MiddleRow, 0);
        state.Select(-1);
        await Assert.That(state.SelectedIndex).IsEqualTo(0);
        await Assert.That(() => state.SetQuery(null!)).Throws<ArgumentNullException>();
    }

    /// <summary>Each documented prefix selects its provider.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Prefixes()
    {
        string[] prefixes = [string.Empty, ">", "=", "/", "@", ",", ";", "#", "+", "?"];
        for (var index = 0; index < prefixes.Length; index++)
        {
            await Assert.That(LauncherPrefix.Classify(prefixes[index])).IsEqualTo((LauncherMode)index);
        }

        await Assert.That(LauncherPrefix.Classify("text")).IsEqualTo(LauncherMode.Applications);
        await Assert.That(static () => LauncherPrefix.Classify(null!)).Throws<ArgumentNullException>();
    }
}
