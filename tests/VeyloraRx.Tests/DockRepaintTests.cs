// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Core;
using VeyloraRx.Recovery;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Checks repaint coverage after centered dock controls move over neighbouring controls.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Repaints the entire dock background and full child clients after each reflow.</summary>
    /// <param name="theme">Dock layout family.</param>
    /// <returns>Native update-region assertions.</returns>
    [Test]
    [Arguments("Windows11Dark")]
    [Arguments("Plasma45Dark")]
    [Arguments("macOS27Dark")]
    public async Task DockReflowInvalidatesCompleteSurface(string theme)
    {
        var trace = await SessionTrace(() => CheckDockRepaint(theme));
        await Assert.That(trace).IsEqualTo("True|True|True|True");
    }

    /// <summary>Reads complete native update rectangles after changing the displayed task population.</summary>
    /// <param name="theme">Appearance preset.</param>
    /// <returns>Background, search, task-view and pin repaint coverage.</returns>
    private static List<string> CheckDockRepaint(string theme)
    {
        using var root = new SessionRoot();
        using var model = new ShellModel(root.Path, root.Path);
        using var recovery = new RecoverySession(new NoTakeover());
        model.Save(model.Settings with { Theme = theme });
        using var host = new Desktop(model, recovery) { EnumerateDisplays = static () => [FixtureScreens().Primary] };
        host.Prepare(true);
        var dock = FindWindow(HostClass, "VeyloraRx Dock");
        const int ShowWithoutActivation = 4;
        _ = ShowWindow(dock, ShowWithoutActivation);
        _ = UpdateWindow(dock);
        _ = UpdateWindow(GetDlgItem(dock, (int)ShellPage.Search));
        _ = UpdateWindow(GetDlgItem(dock, Desktop.DesktopsButton));
        _ = UpdateWindow(GetDlgItem(dock, (int)ShellPage.Pins));
        model.Windows = [new(1, 1, "Reflow task", "reflow.exe", string.Empty, false, false)];
        _ = SendMessage(host.Bar, ApplyLayout, 0, 0);
        return
        [
            FullyInvalidated(dock).ToString(),
            FullyInvalidated(GetDlgItem(dock, (int)ShellPage.Windows)).ToString(),
            FullyInvalidated(GetDlgItem(dock, (int)ShellPage.Pins)).ToString(),
            FullyInvalidated(GetDlgItem(dock, (int)ShellPage.Shelf)).ToString(),
        ];
    }

    /// <summary>Checks that the pending repaint covers all client pixels rather than only an exposed edge.</summary>
    /// <param name="window">Native dock or child window.</param>
    /// <returns>Whether the complete client area needs repainting.</returns>
    private static unsafe bool FullyInvalidated(nint window)
    {
        _ = GetClientRect(window, out var client);
        NativeRect pending;
        var dirty = GetUpdateRect(window, (nint)(&pending), 0);
        return dirty != 0 && pending.Left == client.Left && pending.Top == client.Top
            && pending.Right == client.Right && pending.Bottom == client.Bottom;
    }
}
