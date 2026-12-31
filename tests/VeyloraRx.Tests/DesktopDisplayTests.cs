// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using VeyloraRx.Core;
using VeyloraRx.Layout;
using VeyloraRx.Recovery;
using VeyloraRx.Windows;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Exercises injected monitor topologies using windows on a private desktop.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Title of an additional display strip.</summary>
    private const string OtherBarTitle = "VeyloraRx Bar";

    /// <summary>Verifies signed placement, display policies, topology removal and density changes.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task IsolatedDisplayTopology()
    {
        var run = new TaskCompletionSource<List<string>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var worker = new Thread(() => RunIsolated(run, ExerciseTopology)) { IsBackground = true };
        worker.Start();
        const int TimeoutSeconds = 30;
        var trace = await run.Task.WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds));
        string[] expected =
        [
            "0,0,1600,46", "-1280,-180,0,-111", TrueText, TrueText, TrueText, TrueText,
            "36", "56", "-1280,-180,0,-96", "-1280,700,0,784", "failed", "revealed", FalseText,
        ];
        await Assert.That(string.Join('|', trace)).IsEqualTo(string.Join('|', expected));
    }

    /// <summary>Verifies fullscreen detection against only a test-owned window and injected bounds.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task IsolatedFullscreenDetection()
    {
        var run = new TaskCompletionSource<List<string>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var worker = new Thread(() => RunIsolated(run, ExerciseFullscreen)) { IsBackground = true };
        worker.Start();
        const int TimeoutSeconds = 30;
        var trace = await run.Task.WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds));
        await Assert.That(string.Join('|', trace)).IsEqualTo("0|True|True|1|1|1|False");
    }

    /// <summary>Creates and retires strips from synthetic monitor snapshots.</summary>
    /// <returns>Observable window positions.</returns>
    private static List<string> ExerciseTopology()
    {
        var root = Directory.CreateTempSubdirectory("VeyloraRx-topology-");
        try
        {
            using var model = new ShellModel(root.FullName, root.FullName);
            var platform = new NoTakeover();
            using var recovery = new RecoverySession(platform);
            var (primary, secondary) = FixtureScreens();
            DisplayMonitor[] screens = [primary, secondary];
            using var host = new Desktop(model, recovery) { EnumerateDisplays = () => screens };
            host.Prepare(true);
            var trace = new List<string>();
            var bar = FindWindow(HostClass, HostTitle);
            var other = FindWindow(HostClass, OtherBarTitle);
            trace.Add(RectangleText(bar));
            trace.Add(RectangleText(other));
            _ = SendMessage(other, CommandMessage, (nuint)ShellPage.Settings, 0);
            _ = GetWindowRect(GetParent(GetFocus()), out var popup);
            trace.Add((popup.Left < 0).ToString());
            const string Screens = "screens";
            const string LayoutAction = "layout";
            InvokeIsolatedRow(host, model, new(string.Empty, Screens, "Primary"));
            trace.Add((FindWindow(HostClass, OtherBarTitle) == 0).ToString());
            InvokeIsolatedRow(host, model, new(string.Empty, Screens, "All"));
            trace.Add((FindWindow(HostClass, OtherBarTitle) != 0).ToString());
            InvokeIsolatedRow(host, model, new(string.Empty, Screens, "Active"));
            trace.Add((FindWindow(HostClass, OtherBarTitle) == 0).ToString());
            InvokeIsolatedRow(host, model, new(string.Empty, LayoutAction, "Compact"));
            trace.Add(WindowHeight(bar));
            InvokeIsolatedRow(host, model, new(string.Empty, LayoutAction, "Spacious"));
            trace.Add(WindowHeight(bar));
            screens = [secondary];
            _ = Call(host, ThemeText, "Dark");
            trace.Add(RectangleText(bar));
            InvokeIsolatedRow(host, model, new(string.Empty, "edge", string.Empty));
            trace.Add(RectangleText(bar));
            const uint SettingsChanged = 0x1A;
            const uint DisplayChanged = 0x7E;
            const uint LayoutReady = 0x8006;
            _ = SendMessage(bar, SettingsChanged, 0, 0);
            _ = SendMessage(bar, DisplayChanged, 0, 0);
            _ = SendMessage(bar, LayoutReady, 0, 0);
            screens = [];
            trace.Add(Call(host, ThemeText, LightTheme));
            trace.Add(Call(host, "status"));
            trace.Add(platform.Attempted.ToString());
            return trace;
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Defines independent physical monitor and workarea coordinates.</summary>
    /// <returns>The primary and negative-origin display fixtures.</returns>
    private static (DisplayMonitor Primary, DisplayMonitor Secondary) FixtureScreens()
    {
        const int Width = 1600;
        const int Height = 900;
        const int WorkHeight = 860;
        const int Dpi = 96;
        const int Left = -1280;
        const int Top = -200;
        const int OtherBottom = 824;
        const int OtherWorkTop = -180;
        const int OtherWorkBottom = 784;
        const int OtherDpi = 144;
        const long SecondaryHandle = 2;
        var primary = new DisplayMonitor(1, "Primary fixture", new(0, 0, Width, Height), new(0, 0, Width, WorkHeight), Dpi, true);
        var secondary = new DisplayMonitor(SecondaryHandle, "Left fixture", new(Left, Top, 0, OtherBottom), new(Left, OtherWorkTop, 0, OtherWorkBottom), OtherDpi, false);
        return (primary, secondary);
    }

    /// <summary>Feeds model snapshots referring only to an isolated fixture window.</summary>
    /// <returns>Strip visibility while fullscreen conditions change.</returns>
    private static List<string> ExerciseFullscreen()
    {
        var root = Directory.CreateTempSubdirectory("VeyloraRx-fullscreen-");
        try
        {
            using var model = new ShellModel(root.FullName, root.FullName);
            var platform = new NoTakeover();
            using var recovery = new RecoverySession(platform);
            const int Width = 800;
            const int Height = 600;
            const int Dpi = 96;
            const uint PopupStyle = 0x80000000;
            const uint NoActivation = 0x10;
            var area = new DisplayBounds(0, 0, Width, Height);
            using var fixture = new OwnedWindow(CreateWindowEx(0, HostClass, "Fullscreen fixture", PopupStyle, 0, 0, Width, Height, 0, 0, 0, 0));
            using var host = new Desktop(model, recovery) { EnumerateDisplays = () => [new(1, "Fixture", area, area, Dpi, true)] };
            host.Prepare(true);
            var bar = FindWindow(HostClass, HostTitle);
            var task = new WindowItem(fixture.Window, (uint)Environment.ProcessId, "Fixture", string.Empty, string.Empty, false, true);
            model.Windows = [task];
            model.State.Close();
            _ = Call(host, ThemeText, "Dark");
            var trace = new List<string> { IsWindowVisible(bar).ToString(CultureInfo.InvariantCulture) };
            CheckHiddenStatus(host, model, trace);
            model.Windows = [task with { IsMinimized = true }];
            _ = SendMessage(bar, ForegroundEvent, 0, 0);
            _ = Call(host, ThemeText, LightTheme);
            trace.Add(IsWindowVisible(bar).ToString(CultureInfo.InvariantCulture));
            model.Windows = [task];
            _ = SetWindowPos(fixture.Window, 0, 1, 0, Width, Height, NoActivation);
            _ = Call(host, ThemeText, "Dark");
            trace.Add(IsWindowVisible(bar).ToString(CultureInfo.InvariantCulture));
            _ = SetWindowPos(fixture.Window, 0, 0, 0, Width - 1, Height, NoActivation);
            _ = Call(host, ThemeText, LightTheme);
            _ = SetWindowPos(fixture.Window, 0, 0, 1, Width, Height - 1, NoActivation);
            _ = Call(host, ThemeText, "Dark");
            _ = SetWindowPos(fixture.Window, 0, 0, 0, Width, Height - 1, NoActivation);
            _ = Call(host, ThemeText, LightTheme);
            _ = SetWindowPos(fixture.Window, 0, 0, 0, Width, Height, NoActivation);
            _ = Call(host, "apps");
            _ = Call(host, ThemeText, LightTheme);
            trace.Add(IsWindowVisible(bar).ToString(CultureInfo.InvariantCulture));
            trace.Add(platform.Attempted.ToString());
            return trace;
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Reads the complete physical rectangle of a fixture window.</summary>
    /// <param name="window">Fixture window.</param>
    /// <returns>Invariant coordinate text.</returns>
    private static string RectangleText(nint window)
    {
        _ = GetWindowRect(window, out var rect);
        return string.Create(CultureInfo.InvariantCulture, $"{rect.Left},{rect.Top},{rect.Right},{rect.Bottom}");
    }

    /// <summary>Reads the physical strip height.</summary>
    /// <param name="window">Fixture window.</param>
    /// <returns>Invariant height.</returns>
    private static string WindowHeight(nint window)
    {
        _ = GetWindowRect(window, out var rect);
        return (rect.Bottom - rect.Top).ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Checks that a hidden strip does not sample unless the performance panel is open.</summary>
    /// <param name="host">The private desktop.</param>
    /// <param name="model">The active shell model.</param>
    /// <param name="trace">Observed sample counts.</param>
    private static void CheckHiddenStatus(Desktop host, ShellModel model, List<string> trace)
    {
        var count = model.Samples.Count;
        _ = SendMessage(host.Bar, HealthTick, 1, 0);
        trace.Add((model.Samples.Count == count).ToString());
        model.State.Open(Core.ShellPage.Performance);
        _ = SendMessage(host.Bar, HealthTick, 1, 0);
        trace.Add((model.Samples.Count == count + 1).ToString());
        model.State.Close();
        _ = Call(host, RevealCommand);
        _ = SendMessage(host.Bar, ApplyLayout, 0, 0);
        _ = Call(host, "resume");
    }
}
