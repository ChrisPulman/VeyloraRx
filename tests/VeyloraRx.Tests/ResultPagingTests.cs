// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Core;
using VeyloraRx.Recovery;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Checks result paging on a private desktop with real native list controls.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Checks sub-notch motion, system settings and focus boundaries.</summary>
    /// <returns>Asynchronous assertions over the isolated desktop.</returns>
    [Test]
    public async Task ResultsScrollWithoutInvocation()
    {
        var trace = await SessionTrace(ExercisePaging);
        await Assert.That(trace).IsEqualTo("False|False|False|True|0|True|1|True|1|True|True|True|True|True|True|True|True|True|False|False");
    }

    /// <summary>Reads the native top index after actual list movement.</summary>
    /// <returns>Results in event order.</returns>
    private static List<string> ExercisePaging()
    {
        const int List = 201;
        const int TopIndex = 0x18E;
        const int HalfStep = -60;
        const int Down = -120;
        const int Up = 120;
        const int Control = 8;
        using var root = new SessionRoot();
        using var model = new ShellModel(root.Path, root.Path);
        using var recovery = new RecoverySession(new NoTakeover());
        var lines = Desktop.ReadScrollLines();
        using var host = new Desktop(model, recovery) { ScrollLines = () => lines, KeyState = static _ => 0 };
        host.Prepare(true);
        var list = GetDlgItem(host.Panel, List);
        var trace = new List<string> { Wheel(host, host.Panel, Down).ToString() };
        model.State.Open(ShellPage.Access);
        lines = 1;
        trace.Add(Wheel(host, host.Bar, Down).ToString());
        trace.Add(Wheel(host, list, Down, Control).ToString());
        trace.Add(Wheel(host, list, HalfStep).ToString());
        trace.Add(SendMessage(list, TopIndex, 0, 0).ToString());
        trace.Add(Wheel(host, host.Panel, HalfStep).ToString());
        trace.Add(SendMessage(list, TopIndex, 0, 0).ToString());
        lines = 0;
        trace.Add(Wheel(host, list, Down).ToString());
        trace.Add(SendMessage(list, TopIndex, 0, 0).ToString());
        lines = uint.MaxValue;
        trace.Add(Wheel(host, list, Down).ToString());
        trace.Add((SendMessage(list, TopIndex, 0, 0) > 1).ToString());
        trace.Add(Wheel(host, list, Up).ToString());
        trace.Add((SendMessage(list, TopIndex, 0, 0) == 1).ToString());
        CheckPageButtons(host, model, trace);
        return trace;
    }

    /// <summary>Checks pointer and keyboard paging with a short list and gallery fallback.</summary>
    /// <param name="host">Private desktop.</param>
    /// <param name="model">Selection under test.</param>
    /// <param name="trace">Observed behaviour.</param>
    private static void CheckPageButtons(Desktop host, ShellModel model, List<string> trace)
    {
        const int PageUp = 0x21;
        const int PageDown = 0x22;
        const int Down = -120;
        _ = SendMessage(host.Panel, CommandMessage, Desktop.PreviousPageButton, 0);
        trace.Add((model.State.SelectedIndex == 0).ToString());
        _ = SendMessage(host.Panel, CommandMessage, Desktop.NextPageButton, 0);
        trace.Add((model.State.SelectedIndex > 1 && model.State.Page == ShellPage.Access).ToString());
        _ = UpdateWindow(GetDlgItem(host.Panel, Desktop.PreviousPageButton));
        _ = UpdateWindow(GetDlgItem(host.Panel, Desktop.NextPageButton));
        trace.Add((SnapKeyPress(host, PageUp) && model.State.SelectedIndex == 0).ToString());
        trace.Add((SnapKeyPress(host, PageDown) && model.State.SelectedIndex > 0).ToString());
        model.State.SetQuery("no result for this phrase");
        trace.Add(Wheel(host, host.Panel, Down).ToString());
        model.State.Open(ShellPage.Search);
        model.State.SetQuery(GalleryQuery);
        trace.Add(Wheel(host, host.Panel, Down).ToString());
        trace.Add(SnapKeyPress(host, PageDown).ToString());
    }

    /// <summary>Delivers the signed high word of a mouse wheel message.</summary>
    /// <param name="host">Test shell.</param>
    /// <param name="target">Window receiving input.</param>
    /// <param name="delta">Wheel units.</param>
    /// <param name="modifiers">Key flags.</param>
    /// <returns>Whether the panel handled the event.</returns>
    private static bool Wheel(Desktop host, nint target, int delta, uint modifiers = 0)
    {
        const int HighWord = 16;
        const uint MouseWheel = 0x20A;
        var message = new NativeMessage { Window = target, Message = MouseWheel, Word = ((uint)delta << HighWord) | modifiers };
        return host.RouteKey(in message, out _);
    }
}
