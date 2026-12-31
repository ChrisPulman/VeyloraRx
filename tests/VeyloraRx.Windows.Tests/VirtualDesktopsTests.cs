// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Windows.Tests;

/// <summary>Verifies desktop thread ownership and supported policy without changing desktops.</summary>
public sealed class VirtualDesktopsTests
{
    /// <summary>Defines an external window identity.</summary>
    private const int ExternalWindow = 2;

    /// <summary>Defines the Control virtual key.</summary>
    private const int ControlKey = 0x11;

    /// <summary>Defines the expected shortcut count.</summary>
    private const int ShortcutCount = 4;

    /// <summary>Defines a complete control shortcut length.</summary>
    private const int ControlInputCount = 6;

    /// <summary>Defines a release-only control shortcut length.</summary>
    private const int ControlReleaseCount = 3;

    /// <summary>Defines a release-only Task View length.</summary>
    private const int TaskViewReleaseCount = 2;

    /// <summary>Defines down/up pairing.</summary>
    private const int PairCount = 2;

    /// <summary>Defines an invalid shortcut.</summary>
    private const DesktopShortcut InvalidShortcut = (DesktopShortcut)99;

    /// <summary>Checks the public UI-thread routing contract.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task RoutesPublicService()
    {
        var results = ProbePublicService();
        foreach (var result in results)
        {
            await Assert.That(result).IsTrue();
        }
    }

    /// <summary>Checks fail-open COM membership and balanced lifetime.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task HandlesComFailures()
    {
        var api = new FakeDesktopApi();
        var platform = new VirtualDesktopPlatform(api);
        await Assert.That(platform.IsCurrent(1)).IsFalse();
        api.Current = 1;
        await Assert.That(platform.IsCurrent(1)).IsTrue();
        api.CurrentResult = -1;
        await Assert.That(platform.IsCurrent(1)).IsTrue();
        api.CreateResult = -1;
        await Assert.That(platform.IsCurrent(1)).IsTrue();
        api.CreateResult = 0;
        api.Manager = 0;
        await Assert.That(platform.IsCurrent(1)).IsTrue();
        platform.Dispose();
        platform.Dispose();
        await Assert.That(platform.IsCurrent(1)).IsTrue();
        await Assert.That(platform.SendShortcut(DesktopShortcut.TaskView)).IsFalse();
        await Assert.That(platform.Follow(1, ExternalWindow)).IsFalse();
        await Assert.That(api.Uninitializations).IsEqualTo(1);
        var unavailable = new FakeDesktopApi { InitializeResult = -1 };
        var fallback = new VirtualDesktopPlatform(unavailable);
        await Assert.That(fallback.IsCurrent(1)).IsTrue();
        await Assert.That(fallback.Follow(1, ExternalWindow)).IsFalse();
        fallback.Dispose();
        await Assert.That(unavailable.Uninitializations).IsEqualTo(0);
    }

    /// <summary>Checks placement membership fails closed when desktop identity is unavailable.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ConfirmsPlacementMembershipOnlyWhenKnown()
    {
        var api = new FakeDesktopApi();
        var platform = new VirtualDesktopPlatform(api);
        await Assert.That(platform.IsKnownCurrent(1)).IsFalse();
        api.Current = 1;
        await Assert.That(platform.IsKnownCurrent(1)).IsTrue();
        api.CurrentResult = -1;
        await Assert.That(platform.IsKnownCurrent(1)).IsFalse();
        api.CreateResult = -1;
        await Assert.That(platform.IsKnownCurrent(1)).IsFalse();
        api.CreateResult = 0;
        api.Manager = 0;
        await Assert.That(platform.IsKnownCurrent(1)).IsFalse();
        platform.Dispose();
        await Assert.That(platform.IsKnownCurrent(1)).IsFalse();
        var unavailable = new FakeDesktopApi { InitializeResult = -1 };
        using var fallback = new VirtualDesktopPlatform(unavailable);
        await Assert.That(fallback.IsKnownCurrent(1)).IsFalse();
        await Assert.That(fallback.IsCurrent(1)).IsTrue();
    }

    /// <summary>Checks owned-window movement only to an existing queried desktop.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task FollowsOnlyOwnedSurfaces()
    {
        var api = new FakeDesktopApi();
        using var platform = new VirtualDesktopPlatform(api);
        await Assert.That(platform.Follow(1, ExternalWindow)).IsTrue();
        await Assert.That(api.Moves).IsEqualTo(1);
        api.Current = 1;
        await Assert.That(platform.Follow(1, ExternalWindow)).IsTrue();
        await Assert.That(api.Moves).IsEqualTo(1);
        api.Current = 0;
        api.ShellProcess = 0;
        await Assert.That(platform.Follow(1, ExternalWindow)).IsFalse();
        api.ShellProcess = (uint)Environment.ProcessId;
        api.ForegroundProcess = 0;
        await Assert.That(platform.Follow(1, ExternalWindow)).IsFalse();
        api.ForegroundProcess = (uint)Environment.ProcessId;
        await Assert.That(platform.Follow(1, ExternalWindow)).IsFalse();
        api.ForegroundProcess = uint.MaxValue;
        api.CurrentResult = -1;
        await Assert.That(platform.Follow(1, ExternalWindow)).IsFalse();
        api.CurrentResult = 0;
        api.DesktopResult = -1;
        await Assert.That(platform.Follow(1, ExternalWindow)).IsFalse();
        api.DesktopResult = 0;
        api.Desktop = Guid.Empty;
        await Assert.That(platform.Follow(1, ExternalWindow)).IsFalse();
        api.Desktop = Guid.NewGuid();
        api.MoveResult = -1;
        await Assert.That(platform.Follow(1, ExternalWindow)).IsFalse();
        api.CreateResult = -1;
        await Assert.That(platform.Follow(1, ExternalWindow)).IsFalse();
        api.CreateResult = 0;
        api.Manager = 0;
        await Assert.That(platform.Follow(1, ExternalWindow)).IsFalse();
    }

    /// <summary>Checks exact shortcut pairing and partial insertion cleanup with no real input.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task PairsShortcutEvents()
    {
        var api = new FakeDesktopApi();
        using var platform = new VirtualDesktopPlatform(api);
        await Assert.That(platform.SendShortcut(DesktopShortcut.TaskView)).IsTrue();
        await Assert.That(api.Inputs[0].Length).IsEqualTo(ShortcutCount);
        await Assert.That(platform.SendShortcut(DesktopShortcut.Next)).IsTrue();
        await Assert.That(platform.SendShortcut(DesktopShortcut.Previous)).IsTrue();
        await Assert.That(platform.SendShortcut(DesktopShortcut.Create)).IsTrue();
        await Assert.That(api.Inputs[1].Length).IsEqualTo(ControlInputCount);
        foreach (var batch in api.Inputs)
        {
            var half = batch.Length / PairCount;
            for (var index = 0; index < half; index++)
            {
                var down = batch[index];
                var up = batch[batch.Length - index - 1];
                await Assert.That(down.KeyUp).IsFalse();
                await Assert.That(up).IsEqualTo(down with { KeyUp = true });
            }
        }

        await Assert.That(platform.SendShortcut(InvalidShortcut)).IsFalse();
        api.HeldKey = ControlKey;
        await Assert.That(platform.SendShortcut(DesktopShortcut.TaskView)).IsFalse();
        api.HeldKey = 0;
        api.SendResult = 0;
        await Assert.That(platform.SendShortcut(DesktopShortcut.TaskView)).IsFalse();
        api.SendResult = 1;
        await Assert.That(platform.SendShortcut(DesktopShortcut.TaskView)).IsFalse();
        await Assert.That(api.Inputs[^1].Length).IsEqualTo(TaskViewReleaseCount);
        await Assert.That(platform.SendShortcut(DesktopShortcut.Next)).IsFalse();
        await Assert.That(api.Inputs[^1].Length).IsEqualTo(ControlReleaseCount);
        foreach (var key in api.Inputs[^1])
        {
            await Assert.That(key.KeyUp).IsTrue();
        }
    }

    /// <summary>Exercises public state synchronously on a single thread.</summary>
    /// <returns>The service contract results.</returns>
    private static List<bool> ProbePublicService()
    {
        var platform = new FakeDesktopPlatform();
        var service = new VirtualDesktops(platform, Environment.CurrentManagedThreadId);
        var results = new List<bool>
        {
            service.IsCurrent(0), service.IsCurrent(1), service.ShowTaskView(), service.Next(), service.Previous(), service.Create(),
            service.Follow(1, ExternalWindow), !service.Follow(0, ExternalWindow), !service.Follow(1, 0), platform.Shortcuts.Count == ShortcutCount,
        };
        platform.Result = false;
        results.Add(!service.IsCurrent(1));
        results.Add(!service.ShowTaskView());
        results.Add(!service.Next());
        results.Add(!service.Previous());
        results.Add(!service.Create());
        results.Add(!service.Follow(1, ExternalWindow));
        service.Dispose();
        service.Dispose();
        results.Add(platform.Disposed);
        results.Add(service.IsCurrent(1));
        results.Add(!service.ShowTaskView());
        results.Add(!service.Next());
        results.Add(!service.Previous());
        results.Add(!service.Create());
        results.Add(!service.Follow(1, ExternalWindow));
        var wrongPlatform = new FakeDesktopPlatform();
        var wrongThread = new VirtualDesktops(wrongPlatform, Environment.CurrentManagedThreadId + 1);
        results.Add(wrongThread.IsCurrent(1));
        results.Add(!wrongThread.ShowTaskView());
        wrongThread.Dispose();
        results.Add(!wrongPlatform.Disposed);
        return results;
    }
}
