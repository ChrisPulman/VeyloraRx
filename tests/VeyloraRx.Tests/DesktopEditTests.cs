// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Settings;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Verifies user-initiated settings resolution and repeated keyboard input.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Names the only interactive action that replaces external edits.</summary>
    private const string ReplaceChoice = "replace";

    /// <summary>Names the preferences file in a disposable test directory.</summary>
    private const string PreferencesFile = "settings.json";

    /// <summary>Exercises valid, obsolete and conflicting overwrite requests.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task InteractiveSettingsConflict()
    {
        var trace = await SessionTrace(CheckConflict);
        await Assert.That(trace).IsEqualTo("Settings|cancel|True|failed|True|False|True|Settings|Notifications");
    }

    /// <summary>Ensures recovery preserves both inputs and starts alongside Explorer.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task InvalidLocalStorage()
    {
        using var root = new SessionRoot();
        const string Corrupt = "{";
        var path = Path.Combine(root.Path, PreferencesFile);
        await File.WriteAllTextAsync(path, Corrupt);
        await File.WriteAllBytesAsync(Path.Combine(root.Path, "shelf.txt"), [0xFF]);
        using var model = new ShellModel(root.Path, root.Path);
        await Assert.That(model.Settings.Takeover).IsFalse();
        await Assert.That(model.Shelf.HasInvalidStorage).IsTrue();
        await Assert.That(model.Alerts.Count).IsEqualTo(0x2);
        await Assert.That(await File.ReadAllTextAsync(path)).IsEqualTo(Corrupt);
    }

    /// <summary>Prevents repeated destructive actions and tests same-application filtering.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task HeldKeysAndWindowGroups()
    {
        var trace = await SessionTrace(CheckHeldKeys);
        await Assert.That(trace).IsEqualTo("True|True|Windows|True|True|True|True");
    }

    /// <summary>Captures disk contents around local and remote preference attempts.</summary>
    /// <returns>Observed choices, file and panel states.</returns>
    private static List<string> CheckConflict()
    {
        using var fixture = new RoutingFixture { ControlPressed = true };
        var model = fixture.Model;
        var disk = new SettingsStore(Path.Combine(fixture.Root.FullName, PreferencesFile));
        disk.Save(model.Settings with { Theme = LightTheme }, true);
        var original = File.ReadAllText(disk.Path);
        var clock = new Tile(string.Empty, "clock", string.Empty);
        var replace = new Tile(string.Empty, ShellModel.ConflictVerb, ReplaceChoice);
        fixture.Invoke(clock);
        var trace = new List<string> { model.State.Page.ToString(), model.Rows[0].Target };
        fixture.Invoke(model.Rows[0]);
        fixture.Invoke(replace);
        trace.Add((File.ReadAllText(disk.Path) == original).ToString());
        fixture.Invoke(clock);
        trace.Add(Call(fixture.Host, "theme", "Dark"));
        trace.Add(model.Settings.ShowClock.ToString());
        fixture.Invoke(replace);
        trace.Add(disk.Load().ShowClock.ToString());
        trace.Add((model.Settings.Theme == "System").ToString());
        disk.Save(model.Settings with { Theme = LightTheme }, true);
        fixture.Keys(new(string.Empty, RoutingLaunchVerb, disk.Path), 0x50);
        trace.Add(model.State.Page.ToString());
        fixture.Invoke(new(string.Empty, "reload", string.Empty));
        fixture.Keys(new(string.Empty, RoutingLaunchVerb, string.Empty), 0x50);
        trace.Add(model.State.Page.ToString());
        return trace;
    }

    /// <summary>Feeds actual message flags to a private window using an injected window catalogue.</summary>
    /// <returns>The resulting keyboard and grouping observations.</returns>
    private static List<string> CheckHeldKeys()
    {
        const int Repeat = 0x40000000;
        const int Group = 0x47;
        const int Delete = 0x2E;
        using var fixture = new RoutingFixture { ControlPressed = true };
        var item = new Tile(string.Empty, RoutingWindowVerb, "20");
        foreach (var key in new[] { Delete, Group, 0x50, 0x1B, 0xD, 0x41 })
        {
            fixture.Keys(item, key, data: Repeat);
        }

        fixture.Keys(item, Delete, false, Repeat);
        fixture.ControlPressed = false;
        foreach (var key in new[] { Delete, 0x1B, 0xD, Group })
        {
            fixture.Keys(item, key, data: Repeat);
        }

        fixture.Keys(item, Delete, false, Repeat);
        fixture.ControlPressed = true;
        var model = fixture.Model;
        var trace = new List<string> { (fixture.Windows.Calls.Count == 0).ToString(), (model.ApplicationFilter is null).ToString() };
        fixture.Keys(default, Group);
        fixture.Keys(item with { Target = "999" }, Group);
        fixture.Keys(item, Group);
        trace.Add(model.State.Page.ToString());
        trace.Add((model.ApplicationFilter?.Handle == 0x14).ToString());
        model.Windows = [model.Windows[0], new(0x33, 0x20, "Another application", string.Empty, string.Empty, false, false)];
        model.Project();
        trace.Add((model.Rows.Count == 1).ToString());
        var protectedEscape = new NativeMessage { Window = GetFocus(), Message = 0x100, Word = 0x1B };
        var forwarded = !fixture.Host.RouteKey(protectedEscape, out var bypass) && bypass;
        trace.Add((forwarded && model.ApplicationFilter is not null).ToString());
        fixture.ControlPressed = false;
        _ = PostMessage(GetFocus(), 0x100, 0x1B, 0);
        _ = PostMessage(fixture.Bar, 0x10, 0, 0);
        _ = fixture.Host.Pump();
        trace.Add((model.ApplicationFilter is null).ToString());
        return trace;
    }
}
