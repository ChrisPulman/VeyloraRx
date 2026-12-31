// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Windows.Tests;

/// <summary>Verifies command policy without changing the working desktop.</summary>
public sealed class WindowCatalogTests
{
    /// <summary>Defines expected repeated commands.</summary>
    private const int RepeatedCommands = 2;

    /// <summary>Defines a stale process.</summary>
    private const uint StaleProcess = 9;

    /// <summary>Defines an unsupported placement.</summary>
    private const SnapPosition InvalidPosition = (SnapPosition)99;

    /// <summary>Checks application identity precedence and unknown process handling.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task MatchesKnownApplications()
    {
        const uint process = 2;
        var item = new WindowItem(1, process, "Editor", "editor.app", "editor.exe", false, false);
        await Assert.That(() => WindowCatalog.SameApplication(null!, item)).Throws<ArgumentNullException>();
        await Assert.That(() => WindowCatalog.SameApplication(item, null!)).Throws<ArgumentNullException>();
        await Assert.That(WindowCatalog.SameApplication(item, item with { ApplicationId = "EDITOR.APP" })).IsTrue();
        await Assert.That(WindowCatalog.SameApplication(item, item with { ApplicationId = "other.app" })).IsFalse();
        await Assert.That(WindowCatalog.SameApplication(item with { ApplicationId = string.Empty }, item)).IsTrue();
        await Assert.That(WindowCatalog.SameApplication(item, item with { ApplicationId = string.Empty, ExecutablePath = "other.exe" })).IsFalse();
        var unknown = item with { ApplicationId = string.Empty, ExecutablePath = string.Empty };
        await Assert.That(WindowCatalog.SameApplication(unknown, item)).IsTrue();
        await Assert.That(WindowCatalog.SameApplication(item, unknown)).IsTrue();
        await Assert.That(WindowCatalog.SameApplication(unknown, unknown with { ProcessId = 0 })).IsFalse();
        await Assert.That(WindowCatalog.SameApplication(unknown with { ProcessId = 0 }, unknown)).IsFalse();
        await Assert.That(WindowCatalog.SameApplication(unknown, unknown with { ProcessStartTime = 1 })).IsFalse();
    }

    /// <summary>Rejects recycled native process and thread identities before commands.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task RejectsRecycledIdentities()
    {
        var api = new FakeNativeApi();
        var system = new NativeWindowSystem(api);
        var catalog = new WindowCatalog(system);
        var item = catalog.GetWindows()[0];
        await Assert.That(item.ProcessStartTime).IsEqualTo(api.Creation);
        await Assert.That(item.ThreadId).IsEqualTo(api.ThreadId);
        await Assert.That(catalog.Activate(item)).IsTrue();
        await Assert.That(catalog.Activate(item with { ThreadId = 0, ProcessStartTime = 0 })).IsTrue();
        api.Creation++;
        await Assert.That(catalog.Activate(item)).IsFalse();
        await Assert.That(catalog.Close(item)).IsFalse();
        await Assert.That(api.CloseCount).IsEqualTo(0);
        api.Creation = item.ProcessStartTime;
        api.ThreadId++;
        await Assert.That(catalog.Toggle(item)).IsFalse();
        api.ThreadId = item.ThreadId;
        api.TimesResult = 0;
        await Assert.That(catalog.Snap(item, SnapPosition.Left)).IsFalse();
        await Assert.That(catalog.GetWindows()[0].ProcessStartTime).IsEqualTo(0);
        api.Process = 0;
        await Assert.That(catalog.Activate(item)).IsFalse();
    }

    /// <summary>Checks successful command routing.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task RoutesCommands()
    {
        var system = new FakeWindowSystem();
        var catalog = new WindowCatalog(system);
        var item = system.Items[0];
        await Assert.That(catalog.GetWindows()).IsEqualTo(system.Items);
        await Assert.That(catalog.GetWindows(1).Count).IsEqualTo(0);
        await Assert.That(catalog.Activate(item)).IsTrue();
        await Assert.That(catalog.Toggle(item)).IsTrue();
        system.Foreground = item.Handle;
        await Assert.That(catalog.Toggle(item)).IsTrue();
        await Assert.That(catalog.Close(item)).IsTrue();
        await Assert.That(catalog.Snap(item, SnapPosition.Left)).IsTrue();
        await Assert.That(catalog.Snap(item, SnapPosition.Right)).IsTrue();
        await Assert.That(catalog.Snap(item, SnapPosition.Maximize)).IsTrue();
        await Assert.That(catalog.ShowDesktop()).IsTrue();
        await Assert.That(system.Activations).IsEqualTo(RepeatedCommands);
        await Assert.That(system.Minimizations).IsEqualTo(RepeatedCommands);
        system.Items = [item with { Title = "Updated", ApplicationId = "updated.app", ExecutablePath = "updated.exe", IsActive = true }];
        var refreshed = catalog.GetWindows()[0];
        await Assert.That(refreshed.Title).IsEqualTo("Updated");
        await Assert.That(refreshed.ApplicationId).IsEqualTo("updated.app");
        await Assert.That(refreshed.ExecutablePath).IsEqualTo("updated.exe");
        await Assert.That(refreshed.IsActive).IsTrue();
        await Assert.That(item.Title).IsEqualTo("Editor");
    }

    /// <summary>Rejects stale and invalid task identities.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task RejectsInvalidTasks()
    {
        var system = new FakeWindowSystem();
        var catalog = new WindowCatalog(system);
        var item = system.Items[0];
        await Assert.That(() => catalog.Activate(null!)).Throws<ArgumentNullException>();
        await Assert.That(() => catalog.Toggle(null!)).Throws<ArgumentNullException>();
        await Assert.That(() => catalog.Close(null!)).Throws<ArgumentNullException>();
        await Assert.That(() => catalog.Snap(null!, SnapPosition.Left)).Throws<ArgumentNullException>();
        await Assert.That(catalog.Activate(item with { Handle = 0 })).IsFalse();
        await Assert.That(catalog.Activate(item with { ProcessId = 0 })).IsFalse();
        await Assert.That(catalog.Activate(item with { ProcessId = StaleProcess })).IsFalse();
        await Assert.That(catalog.Toggle(item with { ProcessId = StaleProcess })).IsFalse();
        await Assert.That(catalog.Close(item with { ProcessId = StaleProcess })).IsFalse();
        await Assert.That(catalog.Snap(item with { ProcessId = StaleProcess }, SnapPosition.Left)).IsFalse();
        await Assert.That(catalog.Snap(item, InvalidPosition)).IsFalse();
        system.Result = false;
        await Assert.That(catalog.Activate(item)).IsFalse();
        await Assert.That(catalog.Toggle(item)).IsFalse();
        system.Foreground = item.Handle;
        await Assert.That(catalog.Toggle(item)).IsFalse();
        await Assert.That(catalog.Close(item)).IsFalse();
        await Assert.That(catalog.Snap(item, SnapPosition.Left)).IsFalse();
        await Assert.That(catalog.ShowDesktop()).IsFalse();
        system.Items = [item with { ProcessId = StaleProcess }];
        await Assert.That(catalog.ShowDesktop()).IsFalse();
        system.Items = [];
        await Assert.That(catalog.ShowDesktop()).IsTrue();
    }

    /// <summary>Checks the native read-only discovery route.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ReadsLiveWindows()
    {
        var catalog = new WindowCatalog();
        var items = catalog.GetWindows();
        foreach (var item in items)
        {
            await Assert.That(item.Handle != 0 && item.ProcessId != 0 && item.Title.Length > 0).IsTrue();
        }
    }
}
