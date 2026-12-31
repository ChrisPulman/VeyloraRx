// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Text;
using VeyloraRx.Windows;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Verifies grouping separately from the path used for activation.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Checks matches arrive from the cache and disappear with the task.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task ShortcutJoinsRunningGroup()
    {
        var trace = await SessionTrace(ExerciseShortcutDock);
        await Assert.That(trace).IsEqualTo("True|True|True");
    }

    /// <summary>Checks a warm shortcut can be projected across screens without managed allocation.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task CachedShortcutProjection()
    {
        const int Repeats = 1024;
        const int Slots = 3;
        using var root = new SessionRoot();
        var app = Path.Combine(root.Path, "Editor.exe");
        var link = CreateEditorShortcut(root.Path, app);
        using var ready = new ManualResetEventSlim();
        using var icons = new ApplicationIcons(static (_, _, _) => null, ready.Set);
        var projection = new DockProjection();
        string[] pins = [link, "unrelated.exe"];
        var item = new WindowItem(1, 1, "Edit", string.Empty, app, false, true);
        projection.Start(Slots, pins, icons);
        await Assert.That(ready.Wait(WorkerTimeoutMilliseconds)).IsTrue();
        projection.Start(Slots, pins, icons);
        projection.Add(item);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < Repeats; i++)
        {
            projection.Start(Slots, pins, icons);
            projection.Add(item);
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        await Assert.That(allocated).IsEqualTo(0L);
        await Assert.That(projection[0].Pin).IsEqualTo(link);
        await Assert.That(projection[0].Task).IsEqualTo(item);
        await Assert.That(ApplicationIcons.ResolveShortcut(@"\\server\unknown.lnk")).IsEmpty();
    }

    /// <summary>Lets the worker signal a private desktop before directing a click to its original pin.</summary>
    /// <returns>Observed grouping, activation and fallback.</returns>
    private static List<string> ExerciseShortcutDock()
    {
        const int FirstTask = 300;
        const int Handle = 10;
        using var fixture = new RoutingFixture();
        var model = fixture.Model;
        var app = Path.Combine(fixture.Root.FullName, "Editor.exe");
        var shortcut = CreateEditorShortcut(fixture.Root.FullName, app);
        model.Save(model.Settings with { Pins = [shortcut] });
        model.Windows = [new(Handle, 1, "Editor", "Editor", app, false, false)];
        _ = SendMessage(fixture.Bar, ApplyLayout, 0, 0);
        var dock = FindWindow(HostClass, "VeyloraRx Dock");
        var grouped = SpinWait.SpinUntil(
            () =>
            {
                _ = SendMessage(fixture.Host.Panel, Desktop.IconsMessage, 0, 0);
                return IsWindowVisible(GetDlgItem(dock, FirstTask + 1)) == 0;
            },
            WorkerTimeoutMilliseconds);
        var trace = new List<string> { grouped.ToString() };
        _ = SendMessage(dock, CommandMessage, FirstTask, 0);
        trace.Add(fixture.Windows.Calls.Contains("activate:10").ToString());
        model.Windows = [];
        _ = SendMessage(fixture.Bar, ApplyLayout, 0, 0);
        _ = SendMessage(dock, CommandMessage, FirstTask, 0);
        trace.Add((fixture.Launches.Count == 1 && fixture.Launches[0] == shortcut).ToString());
        return trace;
    }

    /// <summary>Writes an isolated Unicode LinkInfo record for the dock fixture.</summary>
    /// <param name="directory">Private test directory.</param>
    /// <param name="app">Executable identity. No launch occurs.</param>
    /// <returns>Shortcut path.</returns>
    private static string CreateEditorShortcut(string directory, string app)
    {
        const int Header = 76;
        const int ClassOffset = 4;
        const int FlagsOffset = 20;
        const int InfoHeader = 36;
        const int UnicodeOffset = 28;
        const int LinkInfo = 2;
        var name = Path.Combine(directory, "Editor.LNK");
        var target = Encoding.Unicode.GetBytes($"{app}\0");
        var bytes = new byte[Header + InfoHeader + target.Length];
        bytes[0] = Header;
        _ = new Guid("00021401-0000-0000-C000-000000000046").TryWriteBytes(bytes.AsSpan(ClassOffset));
        bytes[FlagsOffset] = LinkInfo;
        var block = bytes.AsSpan(Header);
        BinaryPrimitives.WriteInt32LittleEndian(block, block.Length);
        block[sizeof(int)] = InfoHeader;
        block[sizeof(long)] = 1;
        block[UnicodeOffset] = InfoHeader;
        target.CopyTo(block[InfoHeader..]);
        File.WriteAllBytes(name, bytes);
        return name;
    }
}
