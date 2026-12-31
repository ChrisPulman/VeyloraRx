// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Windows;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Checks application grouping, pinned launch actions and native icon rendering.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Checks the dock topology before and after the last window closes.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task DockApplicationGroups()
    {
        var trace = await SessionTrace(ExerciseGroup);
        await Assert.That(trace).IsEqualTo("Windows|True|True|True|True|Notifications");
    }

    /// <summary>Checks grouping by app, image and process lifetime without allocating during refresh.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task CombinesMatchingOwners()
    {
        const string Path = @"C:\Example\Editor.exe";
        const int Slots = 4;
        const int Two = 2;
        const int Repeats = 1024;
        var layout = new DockProjection();
        var owner = new WindowItem(1, 1, "Owner", string.Empty, Path, false, false);
        var child = owner with { Handle = Two, Title = "Child", IsActive = true };
        var process = owner with { ProcessStartTime = 1, ExecutablePath = string.Empty };
        string[] pins = [Path, "missing.lnk"];
        layout.Start(Slots, pins);
        layout.Add(owner);
        layout.Add(child);
        layout.Add(process);
        layout.Add(process);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < Repeats; i++)
        {
            layout.Start(Slots, pins);
            layout.Add(owner);
            layout.Add(child);
            layout.Add(process);
            layout.Add(process);
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        await Assert.That(allocated).IsEqualTo(0L);
        await Assert.That(layout[0].Count).IsEqualTo(Two);
        await Assert.That(layout[0].Task).IsEqualTo(child);
        await Assert.That(layout[0].Caption).IsEqualTo("(2)  Child");
        await Assert.That(layout[1].Caption).IsEqualTo("missing");
        await Assert.That(layout[Two].Count).IsEqualTo(Two);
        await Assert.That(layout.Overflow).IsEqualTo(0);
    }

    /// <summary>Exercises dock clicks using injected window and launch adapters.</summary>
    /// <returns>Observed panel, window and launch results.</returns>
    private static List<string> ExerciseGroup()
    {
        const uint FirstTask = 300;
        const int FirstHandle = 10;
        const int SecondHandle = 20;
        using var fixture = new RoutingFixture();
        var model = fixture.Model;
        var editor = Path.Combine(fixture.Root.FullName, "Editor.exe");
        var pin = Path.Combine(fixture.Root.FullName, "New.lnk");
        File.WriteAllText(pin, string.Empty);
        model.Save(model.Settings with { Pins = [editor, pin] });
        var first = new WindowItem(FirstHandle, 1, "One", "Editor", editor, false, false);
        model.Windows = [first, first with { Handle = SecondHandle, Title = "Two" }, first with { ApplicationId = "Other", Handle = 0x30 }];
        _ = SendMessage(fixture.Bar, ApplyLayout, 0, 0);
        var dock = FindWindow(HostClass, "VeyloraRx Dock");
        _ = SendMessage(dock, CommandMessage, FirstTask, 0);
        var trace = new List<string> { model.State.Page.ToString(), (model.Rows.Count == 0x2).ToString() };
        trace.Add((model.ApplicationFilter == first).ToString());
        _ = SendMessage(fixture.Host.Panel, Desktop.IconsMessage, 0, 0);
        _ = SendMessage(dock, CommandMessage, FirstTask + 1, 0);
        trace.Add((fixture.Launches[0] == pin).ToString());
        _ = SendMessage(fixture.Host.Panel, Desktop.IconsMessage, 0, 0);
        model.Windows = [first];
        _ = SendMessage(fixture.Bar, ApplyLayout, 0, 0);
        _ = SendMessage(dock, CommandMessage, FirstTask, 0);
        trace.Add((fixture.Windows.Calls[^1] == "activate:10").ToString());
        model.Windows = [];
        _ = SendMessage(fixture.Bar, ApplyLayout, 0, 0);
        _ = SendMessage(dock, CommandMessage, FirstTask, 0);
        trace.Add(model.State.Page.ToString());
        return trace;
    }
}
