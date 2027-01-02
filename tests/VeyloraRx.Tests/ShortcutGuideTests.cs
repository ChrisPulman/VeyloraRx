// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Core;

namespace VeyloraRx.Tests;

/// <summary>Checks the shared contextual shortcut guide.</summary>
public sealed partial class ShellModelTests
{
    /// <summary>Leading question marks can match one filename character without losing prefix help.</summary>
    /// <returns>File-only and help projections.</returns>
    [Test]
    public async Task LauncherQuestionPattern()
    {
        using var fixture = new Fixture();
        var model = fixture.Model;
        const string Pattern = "?otes.md";
        var requested = false;
        model.Rank = (query, files) =>
        {
            requested = files && query == Pattern;
            return [];
        };
        Project(model, ShellPage.Search, Pattern);
        await Assert.That(requested).IsTrue();
        Project(model, ShellPage.Search, "? Ctrl+Alt+E");
        await Assert.That(model.Rows[0].Verb).IsEqualTo(ShortcutGuide.BrowserVerb);
    }

    /// <summary>Verifies live menu hints and allocation-free guide filtering.</summary>
    /// <returns>Projection and formatting checks.</returns>
    [Test]
    public async Task FilterShortcutGuide()
    {
        const int Iterations = 1024;
        using var fixture = new Fixture();
        var model = fixture.Model;
        Project(model, ShellPage.Help, "Ctrl+Up");
        const int Contexts = 2;
        await Assert.That(model.Rows.Count).IsEqualTo(Contexts);
        await Assert.That(model.Rows[0].Target).IsEqualTo(nameof(ShellPage.Windows));
        await Assert.That(model.Rows[1].Target).IsEqualTo(nameof(ShellPage.Pins));
        Project(model, ShellPage.Search, "? ctrl+shift+k");
        await Assert.That(model.Rows.Count).IsEqualTo(1);
        var tab = model.Rows[0];
        await Assert.That(tab.Verb).IsEqualTo(ShortcutGuide.BrowserVerb);
        await Assert.That(TileText.Icon(tab)).IsEqualTo(TileText.PageIcon("Files"));
        await Assert.That(TileText.Hint(tab)).Contains("file window");
        await Assert.That(ShortcutGuide.Describe("DUPLICATE TAB")).IsEqualTo(tab.Title);
        await Assert.That(ShortcutGuide.Describe("no-such-binding")).IsEmpty();
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var index = 0; index < Iterations; index++)
        {
            model.Project();
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        await Assert.That(allocated).IsEqualTo(0L);
        var guide = ShortcutGuide.Describe(default);
        foreach (var binding in ExplorerTabBindings.Commands.ToArray())
        {
            await Assert.That(guide).Contains(binding.Menu.Split('\t')[1]);
        }

        foreach (var view in ExplorerRows.MenuItems.ToArray())
        {
            var parts = view.Menu.Split('\t');
            if (parts.Length > 1)
            {
                await Assert.That(guide).Contains(parts[1]);
            }
        }
    }
}
