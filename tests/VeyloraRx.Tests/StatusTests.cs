// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Controls;
using VeyloraRx.Core;

namespace VeyloraRx.Tests;

/// <summary>Checks reuse of the shared taskbar caption for stable samples.</summary>
public sealed class StatusTests
{
    /// <summary>Direct Windows page action.</summary>
    private const string ControlVerb = "control";

    /// <summary>Requests the installed icon for every system utility through the shared cache.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task AdministrationIconsUseRegisteredSystemFiles()
    {
        const int Count = 11;
        const string Scheme = "native:";
        await Assert.That(WindowsShortcuts.Tools.Count).IsEqualTo(Count);
        foreach (var item in SystemControls.Items)
        {
            if (!item.Target.StartsWith(Scheme, StringComparison.Ordinal))
            {
                continue;
            }

            var expected = Path.Combine(Environment.SystemDirectory, item.Target[Scheme.Length..]);
            await Assert.That(Desktop.IconPath(new(item.Title, ControlVerb, item.Id))).IsEqualTo(expected);
            await Assert.That(WindowsShortcuts.Folders.ContainsKey(item.Id)).IsFalse();
        }
    }

    /// <summary>Checks the complete Windows catalogue and the accessibility group in particular.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task WindowsControlsHaveSymbolsAndAccessibilitySymbolsAreDistinct()
    {
        const int Destinations = 15;
        var symbols = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in SystemControls.Items)
        {
            if (SystemControls.RequiresNativeDesktop(item))
            {
                await Assert.That(WindowsShortcuts.Badge(new(item.Title, ShellModel.NativeVerb, item.Id))).IsNotEqualTo("Open");
                continue;
            }

            var icon = WindowsShortcuts.ControlIcon(item.Id);
            await Assert.That(icon).IsNotNull();
            var symbol = TileText.Icon(new(item.Title, ControlVerb, item.Id));
            await Assert.That(symbol).IsEqualTo(icon);
            if (item.Id.StartsWith("easeofaccess", StringComparison.Ordinal))
            {
                await Assert.That(symbols.Add(symbol)).IsTrue();
            }
        }

        await Assert.That(symbols.Count).IsEqualTo(Destinations);
        await Assert.That(TileText.Icon(new("Display", "screens", "All"))).IsEqualTo("\uE7F4");
    }

    /// <summary>Checks accelerator labels and Reveal routing on the rows actually presented to users.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Access_KeyboardActions_ShowTheirGesture()
    {
        const string Direct = ControlVerb;
        var expected = new Dictionary<string, (string Verb, string Label)>(StringComparer.Ordinal)
        {
            ["magnifier-zoom-in"] = (ShellModel.NativeVerb, "Win + Plus"),
            ["magnifier-zoom-out"] = (ShellModel.NativeVerb, "Win + Minus"),
            ["magnifier-close"] = (ShellModel.NativeVerb, "Win + Esc"),
            ["narrator-toggle"] = (ShellModel.NativeVerb, "Win + Ctrl + Enter"),
            ["on-screen-keyboard"] = (ShellModel.NativeVerb, "Win + Ctrl + O"),
            ["live-captions"] = (ShellModel.NativeVerb, "Win + Ctrl + L"),
            ["color-filters-toggle"] = (ShellModel.NativeVerb, "Win + Ctrl + C"),
            ["high-contrast-toggle"] = (Direct, "Left Alt + Left Shift + Print Screen"),
            ["mouse-keys-toggle"] = (Direct, "Left Alt + Left Shift + Num Lock"),
            ["voice-typing-focus"] = (ShellModel.NativeVerb, "Win + Alt + H"),
            ["input-language-next"] = (ShellModel.NativeVerb, "Win + Space"),
            ["input-language-previous"] = (ShellModel.NativeVerb, "Win + Shift + Space"),
            ["input-option-previous"] = (ShellModel.NativeVerb, "Win + Ctrl + Space"),
        };
        var root = Directory.CreateTempSubdirectory();
        try
        {
            using var model = new ShellModel(root.FullName, root.FullName);
            model.State.Open(ShellPage.Access);
            model.Project();
            foreach (var row in model.Rows)
            {
                if (!expected.Remove(row.Target, out var action))
                {
                    continue;
                }

                await Assert.That(row.Verb).IsEqualTo(action.Verb);
                await Assert.That(WindowsShortcuts.Badge(row)).IsEqualTo(action.Label);
            }

            await Assert.That(expected).IsEmpty();
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Checks Windows handoffs, filtering and steady-state costs on the power page.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task PowerPageRoutesAndFilters()
    {
        const int Iterations = 1024;
        const int FixedRows = 2;
        const int BatteryResults = 2;
        string[] ids =
        [
            "powersleep", "panel-power-options", "energyrecommendations", "batterysaver", "batterysaver-usagedetails",
            "windowsupdate", "windowsupdate-restartoptions", "windowsdefender", "recovery", "appsfeatures", "about", "power-menu",
        ];
        var root = Directory.CreateTempSubdirectory();
        try
        {
            using var model = new ShellModel(root.FullName, root.FullName);
            model.State.Open(ShellPage.Power);
            model.Project();
            await Assert.That(model.Rows.Count).IsEqualTo(ids.Length + FixedRows);
            await Assert.That(model.Rows[0].Verb).IsEqualTo("reveal");
            await Assert.That(model.Rows[^1].Verb).IsEqualTo("quit");
            for (var index = 0; index < ids.Length; index++)
            {
                var row = model.Rows[index + 1];
                await Assert.That(row.Target).IsEqualTo(ids[index]);
                await Assert.That(row.Verb).IsEqualTo(row.Target == "power-menu" ? ShellModel.NativeVerb : ControlVerb);
            }

            model.State.SetQuery("BATTERY");
            model.Project();
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < Iterations; i++)
            {
                model.Project();
            }

            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            await Assert.That(allocated).IsEqualTo(0L);
            await Assert.That(model.Rows.Count).IsEqualTo(BatteryResults);
            await Assert.That(model.Rows[0].Target).IsEqualTo("batterysaver");
            await Assert.That(model.Rows[1].Target).IsEqualTo("batterysaver-usagedetails");
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Measures the warmed access catalogue, the ring buffer and both chart writers.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task HistoryAndAccessAreAllocationFreeAfterWarmup()
    {
        const int Iterations = 1024;
        const int RevealRows = 1;
        var root = Directory.CreateTempSubdirectory();
        try
        {
            using var model = new ShellModel(root.FullName, root.FullName);
            model.State.Open(ShellPage.Access);
            _ = SampleAndProject(model);
            var before = GC.GetAllocatedBytesForCurrentThread();
            var length = 0;
            for (var i = 0; i < Iterations; i++)
            {
                length = SampleAndProject(model);
            }

            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            await Assert.That(allocated).IsEqualTo(0L);
            await Assert.That(model.Rows.Count).IsEqualTo(Controls.SystemControls.Items.Count + RevealRows);
            await Assert.That(length).IsEqualTo(model.Samples.Capacity + model.Samples.Capacity);

            model.State.SetQuery("ctrl +shift+  esc");
            model.Project();
            await Assert.That(model.Rows.Count).IsEqualTo(1);
            await Assert.That(model.Rows[0].Target).IsEqualTo("task-manager");
            var badge = WindowsShortcuts.Badge(model.Rows[0]);
            before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < Iterations; i++)
            {
                model.Project();
                badge = WindowsShortcuts.Badge(model.Rows[0]);
            }

            allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            await Assert.That(allocated).IsEqualTo(0L);
            await Assert.That(badge).IsEqualTo("Ctrl + Shift + Esc");
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Verifies that unchanged samples retain the same string and allocate no managed objects.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task SteadyStatusHasNoAllocations()
    {
        const int Cpu = 17;
        const int Memory = 45;
        const int Repeats = 1024;
        var status = new StatusCaption();
        var now = DateTimeOffset.UnixEpoch;
        var previous = status.Format(Cpu, Memory, now);
        var later = now.AddSeconds(1);
        var label = status.Format(Cpu, Memory, later);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < Repeats; i++)
        {
            label = status.Format(Cpu, Memory, later);
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        await Assert.That(allocated).IsEqualTo(0L);
        await Assert.That(ReferenceEquals(previous, label)).IsTrue();
        await Assert.That(label).IsEqualTo("CPU 17%    RAM 45%      Thu  00:00");
        await Assert.That(status.Format(Cpu, Memory, now.AddMinutes(1))).EndsWith("00:01");
        await Assert.That(status.Format(Cpu, Memory, null)).IsEqualTo("CPU 17%    RAM 45%");
    }

    /// <summary>Executes the non-visual work without including test assertions or window painting.</summary>
    /// <param name="model">The active shell model.</param>
    /// <returns>The number of characters written for both charts.</returns>
    private static int SampleAndProject(ShellModel model)
    {
        const int Capacity = 30;
        const int Reading = 45;
        Span<char> buffer = stackalloc char[Capacity];
        model.Samples.Add(new(Reading, Reading, -1, true));
        model.Project();
        return model.Samples.WriteCpuSparkline(buffer) + model.Samples.WriteMemorySparkline(buffer);
    }
}
