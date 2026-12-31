// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Core;
using VeyloraRx.Recovery;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Exercises nonfatal storage failures and application image routing.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Verifies timer backoff and recovery after a failed save.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task RecoversTimerSave()
    {
        using var root = new SessionRoot();
        var path = Path.Combine(root.Path, "plans.json");
        const string Expired = """[{"Title":"Due","Kind":2,"DueAt":"2000-01-01T00:00:00+00:00"}]""";
        await File.WriteAllTextAsync(path, Expired);
        using var model = new ShellModel(root.Path, root.Path);
        using var recovery = new RecoverySession(new NoTakeover());
        using var host = new Desktop(model, recovery);
        await using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            host.CheckTimers(1);
            host.CheckTimers(0x2);
            await Assert.That(model.Plans.Rows[0].IsCompleted).IsFalse();
            await Assert.That(model.Alerts.Count).IsEqualTo(1);
        }

        const long AfterBackoff = 31_000;
        host.CheckTimers(AfterBackoff);
        await Assert.That(model.Plans.Rows[0].IsCompleted).IsTrue();
        await Assert.That(new Plans.PlanBook(path).Rows[0].IsCompleted).IsTrue();
    }

    /// <summary>Preserves pending timers when a storage directory is replaced by a file.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task RecoversMissingTimerDirectory()
    {
        using var root = new SessionRoot();
        var folder = Path.Combine(root.Path, "session");
        _ = Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "plans.json");
        const string Expired = """[{"Title":"Due","Kind":2,"DueAt":"2000-01-01T00:00:00+00:00"}]""";
        await File.WriteAllTextAsync(path, Expired);
        using var model = new ShellModel(root.Path, folder);
        using var recovery = new RecoverySession(new NoTakeover());
        using var host = new Desktop(model, recovery);
        Directory.Move(folder, Path.Combine(root.Path, "original"));
        await File.WriteAllTextAsync(folder, "occupied");
        host.CheckTimers(1);
        await Assert.That(model.Plans.Rows[0].IsCompleted).IsFalse();
        await Assert.That(model.Alerts.Count).IsEqualTo(1);
        File.Delete(folder);
        const long AfterBackoff = 31_000;
        host.CheckTimers(AfterBackoff);
        await Assert.That(new Plans.PlanBook(path).Rows[0].IsCompleted).IsTrue();
    }

    /// <summary>Verifies protected shelf storage cannot end an interactive session.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task RejectsDamagedShelfDrop()
    {
        var trace = await SessionTrace(CheckDropFailure);
        await Assert.That(trace).IsEqualTo("Notifications|True|True|alongside");
    }

    /// <summary>Checks all supported application image sources with a private paint context.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task PrivateImageTargets()
    {
        var trace = await SessionTrace(CheckImageTargets);
        await Assert.That(trace).IsEqualTo("True|True");
    }

    /// <summary>Uses an invalid test-owned file and a real native drop payload.</summary>
    /// <returns>The preserved state and status.</returns>
    private static List<string> CheckDropFailure()
    {
        using var root = new SessionRoot();
        var path = Path.Combine(root.Path, "shelf.txt");
        File.WriteAllBytes(path, [0xFF]);
        using var model = new ShellModel(root.Path, root.Path);
        using var recovery = new RecoverySession(new NoTakeover());
        using var host = new Desktop(model, recovery);
        host.Prepare(true);
        SendDrop(host.Bar, [Path.Combine(root.Path, "test.file")]);
        return
        [
            model.State.Page.ToString(),
            (model.Shelf.Items.Count == 0).ToString(),
            (File.ReadAllBytes(path)[0] == 0xFF).ToString(),
            Call(host, "status"),
        ];
    }

    /// <summary>Requests actual redraws without opening any target or changing the global desktop.</summary>
    /// <returns>Evidence of resolved targets.</returns>
    private static List<string> CheckImageTargets()
    {
        using var root = new SessionRoot();
        using var model = new ShellModel(root.Path, root.Path);
        using var recovery = new RecoverySession(new NoTakeover());
        var observed = new System.Collections.Concurrent.ConcurrentDictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        using var host = new Desktop(model, recovery, iconLoader: (_, path, _) =>
        {
            observed[path] = true;
            const int Shared = 32_512;
            return new(LoadIcon(0, Shared), static _ => true);
        });
        host.Prepare(true);
        var shortcut = Path.Combine(root.Path, "Fixture.lnk");
        var document = Path.Combine(root.Path, "Document.txt");
        model.State.Open(ShellPage.Search);
        Tile[] items =
        [
            new("Program", RoutingLaunchVerb, shortcut),
            new("File", RoutingShelfVerb, document),
            new("Explorer", "explorer", string.Empty),
            new("Manager", RoutingControlVerb, "task-manager"),
            new("Display", RoutingControlVerb, "display"),
            new("Downloads", RoutingControlVerb, "downloads"),
            new("Capture", RoutingControlVerb, "screenshot"),
            new("Gaming", ShellModel.NativeVerb, "gamebar"),
            new("Protection", RoutingControlVerb, "security"),
            new("Window", RoutingWindowVerb, "1") { Window = new(1, 1, "Owner", "app", "owner.exe", false, false) },
        ];
        foreach (var row in items)
        {
            model.Rows.Clear();
            model.Rows.Add(row);
            _ = InvalidateRect(host.Panel, 0, 0);
            _ = UpdateWindow(host.Panel);
        }

        const int Timeout = 5000;
        var programs = SpinWait.SpinUntil(
            () => observed.ContainsKey(Path.Combine(Environment.SystemDirectory, "Taskmgr.exe"))
                && observed.ContainsKey(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"))
                && observed.ContainsKey("downloads")
                && observed.ContainsKey("owner.exe")
                && observed.ContainsKey(shortcut)
                && observed.ContainsKey(document)
                && observed.ContainsKey($"{Windows.PackageCatalog.Prefix}Microsoft.ScreenSketch_8wekyb3d8bbwe!App")
                && observed.ContainsKey($"{Windows.PackageCatalog.Prefix}Microsoft.XboxGamingOverlay_8wekyb3d8bbwe!App")
                && observed.ContainsKey($"{Windows.PackageCatalog.Prefix}Microsoft.SecHealthUI_8wekyb3d8bbwe!SecHealthUI"),
            Timeout);
        _ = SendMessage(host.Panel, Desktop.IconsMessage, 0, 0);
        return [programs.ToString(), (observed.ContainsKey(shortcut) && observed.ContainsKey(document)).ToString()];
    }
}
