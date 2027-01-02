// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Core;
using VeyloraRx.Recovery;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Checks alignment changes on the isolated native desktop.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Light Windows theme for the search layout checks.</summary>
    private const string SearchTheme = "Windows11Light";

    /// <summary>Independent taskbar alignment command.</summary>
    private const string AlignmentVerb = "windows-alignment";

    /// <summary>Cycles independent search widths and checks that other families keep their launcher.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task TaskbarSearchPreference()
    {
        var trace = await SessionTrace(ExerciseSearchDisplay);
        await Assert.That(trace).IsEqualTo("Box|Label|Icon|Hidden|Box|True|True|True");
    }

    /// <summary>The Settings toggle persists independently and displays both choices.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task WindowsAlignmentPreference()
    {
        var trace = await SessionTrace(ExerciseAlignment);
        await Assert.That(trace).IsEqualTo("Windows taskbar alignment    Centred|True|Windows taskbar alignment    Left|True|False");
    }

    /// <summary>Confirms both delayed completion and timer failure restore the original position.</summary>
    /// <returns>Private desktop assertions.</returns>
    [Test]
    public async Task MotionSettlement()
    {
        var trace = await SessionTrace(ExerciseMotion);
        await Assert.That(trace).IsEqualTo("True|True|True|True");
    }

    /// <summary>Checks physical button bounds after each switch without relying on machine preferences.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task TaskbarCommandPlacement()
    {
        var trace = await SessionTrace(ExerciseTaskbar);
        await Assert.That(trace).IsEqualTo("True|True|True|True");
    }

    /// <summary>Measures adjacent search and command controls on the same desktop.</summary>
    /// <returns>Placement checks for centred, left, floating and compact modes.</returns>
    private static List<string> ExerciseTaskbar()
    {
        using var fixture = new RoutingFixture();
        var trace = new List<string>();
        fixture.Invoke(new(string.Empty, ThemeText, SearchTheme));
        var dock = FindWindow(HostClass, "VeyloraRx Dock");
        NativeRect Bounds(ShellPage page)
        {
            _ = GetWindowRect(GetDlgItem(dock, (int)page), out var bounds);
            return bounds;
        }

        var initial = Bounds(ShellPage.Windows);
        var search = Bounds(ShellPage.Search);
        var controls = Bounds(ShellPage.Controls);
        trace.Add((initial.Right == search.Left && search.Right < controls.Left && controls.Right == Bounds(ShellPage.Calendar).Left).ToString());
        fixture.Invoke(new(string.Empty, AlignmentVerb, string.Empty));
        trace.Add((Bounds(ShellPage.Windows).Left < initial.Left).ToString());
        fixture.Invoke(new(string.Empty, ThemeText, "Plasma45Light"));
        search = Bounds(ShellPage.Search);
        trace.Add((search.Left == Bounds(ShellPage.Windows).Right && search.Right > search.Left).ToString());
        fixture.Invoke(new(string.Empty, ThemeText, "macOS27Light"));
        search = Bounds(ShellPage.Search);
        trace.Add((search.Left == search.Right).ToString());
        return trace;
    }

    /// <summary>Exercises the native timer route with a fixed starting point.</summary>
    /// <returns>Position checks before, during and after both timer outcomes.</returns>
    private static List<string> ExerciseMotion()
    {
        const nuint Timer = 2;
        const uint Tick = 0x0113;
        using var root = new SessionRoot();
        using var model = new ShellModel(root.Path, root.Path);
        using var recovery = new RecoverySession(new NoTakeover());
        var accept = false;
        var attempts = 0;
        bool StartTimer(nint window)
        {
            attempts++;
            return accept && window != 0;
        }

        using var host = new Desktop(model, recovery) { StartMotionTimer = StartTimer };
        host.StartPanelMotion(0);
        host.Prepare(true);
        var bar = FindWindow(HostClass, HostTitle);
        _ = GetWindowRect(host.Panel, out var target);
        var trace = new List<string>();
        bool Resting()
        {
            _ = GetWindowRect(host.Panel, out var bounds);
            return target.Left == bounds.Left && target.Top == bounds.Top;
        }

        host.ShowPanel(false);
        var quiet = attempts == 0;
        host.ShowPanel(true);
        trace.Add((quiet && attempts == 1 && Resting()).ToString());
        accept = true;
        host.StartPanelMotion(0);
        trace.Add((!Resting()).ToString());
        _ = SendMessage(bar, Tick, Timer, 0);
        _ = SendMessage(bar, Tick, Timer, 0);
        trace.Add(Resting().ToString());
        host.StartPanelMotion(Environment.TickCount64);
        _ = SendMessage(bar, Tick, Timer, 0);
        _ = SendMessage(bar, ApplyLayout, 0, 0);
        trace.Add(Resting().ToString());
        return trace;
    }

    /// <summary>Runs preference activation and reload through the isolated host.</summary>
    /// <returns>Observed labels and saved values.</returns>
    private static List<string> ExerciseAlignment()
    {
        var root = Directory.CreateTempSubdirectory("VeyloraRx-alignment-");
        try
        {
            using var model = new ShellModel(root.FullName, root.FullName);
            using var recovery = new RecoverySession(new NoTakeover());
            using var host = new Desktop(model, recovery);
            model.Save(model.Settings with { Theme = "Windows11" });
            host.Prepare(true);
            var trace = new List<string>();
            model.State.Open(ShellPage.Settings);
            model.Project();
            var row = model.Rows.Find(static row => row.Verb == AlignmentVerb);
            trace.Add(row.Title);
            InvokeIsolatedRow(host, model, row);
            trace.Add(model.Settings.WindowsLeftAligned.ToString());
            model.State.Open(ShellPage.Settings);
            model.Project();
            row = model.Rows.Find(static row => row.Verb == AlignmentVerb);
            trace.Add(row.Title);
            model.Reload();
            trace.Add(model.Settings.WindowsLeftAligned.ToString());
            InvokeIsolatedRow(host, model, row);
            trace.Add(model.Settings.WindowsLeftAligned.ToString());
            return trace;
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Projects and invokes each choice on an isolated desktop.</summary>
    /// <returns>Saved modes, width ordering and family isolation.</returns>
    private static List<string> ExerciseSearchDisplay()
    {
        using var fixture = new RoutingFixture();
        fixture.Invoke(new(string.Empty, ThemeText, SearchTheme));
        var model = fixture.Model;
        var dock = FindWindow(HostClass, "VeyloraRx Dock");
        var trace = new List<string>();
        int SearchWidth()
        {
            var button = GetDlgItem(dock, (int)ShellPage.Search);
            _ = GetWindowRect(button, out var bounds);
            var width = bounds.Right - bounds.Left;
            return (width == 0) == (IsWindowVisible(button) == 0) ? width : -1;
        }

        var widths = new List<int>();
        trace.Add(model.Settings.WindowsSearch);
        widths.Add(SearchWidth());
        foreach (var mode in new[] { "Label", "Icon", "Hidden", "Box" })
        {
            model.State.Open(ShellPage.Settings);
            model.Project();
            fixture.Invoke(model.Rows.Find(static row => row.Verb == "windows-search"));
            model.Reload();
            trace.Add(model.Settings.WindowsSearch);
            widths.Add(SearchWidth());
            DrawThemedControls(dock, fixture.Host.Panel);
            if (mode != "Hidden")
            {
                continue;
            }

            fixture.Invoke(new(string.Empty, ThemeText, "Plasma45Light"));
            widths.Add(SearchWidth());
            fixture.Invoke(new(string.Empty, ThemeText, SearchTheme));
        }

        trace.Add((widths[0] > widths[1] && widths[1] > widths[2] && widths[2] > widths[3]).ToString());
        trace.Add((widths[3] == 0 && widths[4] > 0).ToString());
        trace.Add((widths[0] == widths[^1] && widths[0] > 0).ToString());
        return trace;
    }
}
