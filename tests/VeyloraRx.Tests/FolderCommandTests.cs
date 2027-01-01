// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Recovery;

namespace VeyloraRx.Tests;

/// <summary>Exercises Explorer handoffs without opening a user's folders.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Checks every permitted destination and the rejection of unrelated controls.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task ExplorerHandoffs()
    {
        const int Destinations = 20;
        const string Topic = "folder";
        using var root = new SessionRoot();
        using var model = new ShellModel(root.Path, root.Path);
        using var recovery = new RecoverySession(new NoTakeover());
        var opened = new List<string>();
        using var host = new Desktop(model, recovery) { ExecuteControl = opened.Add };
        foreach (var pair in WindowsShortcuts.Folders)
        {
            var response = host.ProcessRequest(new(1, "destination", Topic, [pair.Key]));
            await Assert.That(response.Status).IsEqualTo(WorkerHandoff);
            await Assert.That(response.Result).IsEqualTo(pair.Key);
            await Assert.That(opened[^1]).IsEqualTo(pair.Key);
        }

        foreach (var id in new[] { "restart", "task-manager", "shell:Downloads", "quit", "stop", @"C:\" })
        {
            var rejected = host.ProcessRequest(new(1, "rejected", Topic, [id]));
            await Assert.That(rejected.Error!.Code).IsEqualTo(WorkerUnsupported);
        }

        await Assert.That(opened.Count).IsEqualTo(Destinations);
    }

    /// <summary>Checks the separate panel allowlist, installed icon targets and rejected commands.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task ControlPanelHandoffs()
    {
        const int Destinations = 16;
        const string Topic = "panel";
        using var root = new SessionRoot();
        using var model = new ShellModel(root.Path, root.Path);
        using var recovery = new RecoverySession(new NoTakeover());
        var opened = new List<string>();
        using var host = new Desktop(model, recovery) { ExecuteControl = opened.Add };
        foreach (var (name, id) in WindowsShortcuts.Panels)
        {
            var response = host.ProcessRequest(new(1, "destination", Topic, [name]));
            await Assert.That(response.Status).IsEqualTo(WorkerHandoff);
            await Assert.That(response.Result).IsEqualTo(name);
            await Assert.That(opened[^1]).IsEqualTo(id);
            await Assert.That(Desktop.IconPath(new(name, "control", id))).IsEqualTo(id);
            await Assert.That(WindowsShortcuts.ShellIcons[id]).StartsWith("shell:::{");
            await Assert.That(WindowsShortcuts.Folders.ContainsKey(id)).IsFalse();
        }

        foreach (var name in new[] { "downloads", "restart", "panel-region", "Microsoft.Mouse", "/name" })
        {
            var response = host.ProcessRequest(new(1, "rejected", Topic, [name]));
            await Assert.That(response.Error!.Code).IsEqualTo(WorkerUnsupported);
        }

        await Assert.That(opened.Count).IsEqualTo(Destinations);
    }

    /// <summary>Checks Explorer refusal reaches the caller without exposing private diagnostics.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task ExplorerRefusal()
    {
        using var root = new SessionRoot();
        using var model = new ShellModel(root.Path, root.Path);
        using var recovery = new RecoverySession(new NoTakeover());
        using var host = new Desktop(model, recovery) { ExecuteControl = static _ => throw new System.ComponentModel.Win32Exception() };
        var response = host.ProcessRequest(new(1, "denied", "folder", ["downloads"]));
        await Assert.That(response.Status).IsEqualTo("error");
        await Assert.That(response.Error!.Code).IsEqualTo("failed");
    }
}
