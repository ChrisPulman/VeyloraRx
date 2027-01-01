// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Layout;
using VeyloraRx.Recovery;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Checks shell-adjusted appbar positions on a private desktop.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Simulated displacement from an occupied edge.</summary>
    private const int GrantInset = 64;

    /// <summary>Private monitor height.</summary>
    private const int GrantHeight = 900;

    /// <summary>Reflows the dock when the shell narrows or widens its work area.</summary>
    /// <param name="theme">Display family.</param>
    /// <param name="top">Whether the dock uses the top edge.</param>
    /// <returns>Geometry, overflow and recovery checks.</returns>
    [Test]
    [Arguments("Windows11Light", false)]
    [Arguments("macOS27Dark", true)]
    [Arguments("Plasma45Dark", false)]
    public async Task AdjustedAppBars(string theme, bool top)
    {
        var trace = await SessionTrace(() => CheckAdjustedAppBars(theme, top));
        await Assert.That(trace).IsEqualTo("True|True|True|True|True|True|True");
    }

    /// <summary>Known negotiation failures allow retry. Unexpected errors restore Windows before shutdown.</summary>
    /// <param name="failure">Injected callback failure.</param>
    /// <returns>Ownership and message loop checks.</returns>
    [Test]
    [Arguments("size")]
    [Arguments("native")]
    [Arguments("unexpected")]
    public async Task FailedAppBarChange(string failure)
    {
        var trace = await SessionTrace(() =>
        {
            using var root = new SessionRoot();
            using var probe = new GuardProbe { Ready = true };
            using var recovery = new RecoverySession(probe);
            using var model = new ShellModel(root.Path, root.Path);
            using var host = new Desktop(model, recovery, layout: probe);
            host.Prepare(false);
            _ = Call(host, RevealCommand);
            _ = Call(host, ResumeCommand);
            probe.Grant = (_, bounds) => failure switch
            {
                "size" => bounds with { Bottom = bounds.Top },
                "native" => throw new System.ComponentModel.Win32Exception(),
                _ => throw new IOException(),
            };
            _ = SendMessage(host.Bar, AppBarChangedMessage, 1, 0);
            var released = !probe.Hidden && probe.Reserved.Count == 0;
            var handled = failure == "unexpected" ? host.Pump() == 1 : model.Alerts.Exists(static text => text.Contains("appbar", StringComparison.Ordinal));
            return [released.ToString(), handled.ToString()];
        });
        await Assert.That(trace).IsEqualTo("True|True");
    }

    /// <summary>Simulates an adjacent toolbar on the same monitor.</summary>
    /// <param name="theme">Display family.</param>
    /// <param name="top">Use an upper dock.</param>
    /// <returns>Observations from the private UI thread.</returns>
    private static List<string> CheckAdjustedAppBars(string theme, bool top)
    {
        const int Dpi = 96;
        const int Narrow = 200;
        const int Wide = 960;
        const int RevealId = 100;
        var display = new DisplayBounds(-ThemedScreenWidth, 0, 0, GrantHeight);
        using var root = new SessionRoot();
        using var probe = new GuardProbe { Ready = true };
        using var recovery = new RecoverySession(probe);
        using var model = new ShellModel(root.Path, root.Path);
        model.Save(model.Settings with { Theme = theme, DockEdge = top ? "top" : "bottom", BarEdge = top ? "bottom" : "top", Pins = [Path.Join(root.Path, "Pin.exe")] });
        using var host = new Desktop(model, recovery, layout: probe) { EnumerateDisplays = () => [new(1, "Adjusted", display, display, Dpi, true)] };
        host.Prepare(false);
        _ = Call(host, RevealCommand);
        model.Windows = [new(1, 1, "Running task", string.Empty, string.Empty, false, false)];
        var width = Narrow;
        probe.Grant = (edge, bounds) =>
        {
            var shift = edge == AppBarEdge.Top ? GrantInset : -GrantInset;
            return new(display.Left, bounds.Top + shift, display.Left + width, bounds.Bottom + shift);
        };
        _ = Call(host, ResumeCommand);
        var dock = FindWindow(HostClass, "VeyloraRx Dock");
        _ = GetWindowRect(host.Bar, out var bar);
        _ = GetWindowRect(GetDlgItem(host.Bar, RevealId), out var reveal);
        var trace = new List<string>
        {
            (reveal.Right - bar.Left == Narrow).ToString(),
            InsideGrant(dock, display.Left, width, top, DockStyle.For(Settings.ThemePresets.Family(theme)).Inset).ToString(),
            DockLabel(dock).StartsWith("More", StringComparison.Ordinal).ToString(),
        };
        width = Wide;
        _ = SendMessage(dock, AppBarChangedMessage, 1, 0);
        trace.Add(InsideGrant(dock, display.Left, width, top, DockStyle.For(Settings.ThemePresets.Family(theme)).Inset).ToString());
        trace.Add((DockLabel(dock) == "Windows").ToString());
        probe.Grant = static (_, bounds) => bounds with { Left = bounds.Left - 1 };
        _ = SendMessage(dock, AppBarChangedMessage, 1, 0);
        trace.Add((!probe.Hidden && probe.Reserved.Count == 0 && IsWindowVisible(host.ResumeWindow) != 0).ToString());
        probe.Grant = null;
        _ = Call(host, ResumeCommand);
        trace.Add((probe.Hidden && probe.Reserved.Count == ThemedTwice && IsWindowVisible(host.ResumeWindow) == 0).ToString());
        return trace;
    }

    /// <summary>Checks the dock remains within the granted span at the displaced edge.</summary>
    /// <param name="dock">Dock window.</param>
    /// <param name="left">Granted left edge.</param>
    /// <param name="width">Available span.</param>
    /// <param name="top">Whether the dock is above the work area.</param>
    /// <param name="inset">Theme edge spacing.</param>
    /// <returns>Whether the entire dock fits.</returns>
    private static bool InsideGrant(nint dock, int left, int width, bool top, int inset)
    {
        _ = GetWindowRect(dock, out var bounds);
        var distance = top ? bounds.Top : GrantHeight - bounds.Bottom;
        return bounds.Left >= left && bounds.Right <= left + width && distance == GrantInset + inset;
    }
}
