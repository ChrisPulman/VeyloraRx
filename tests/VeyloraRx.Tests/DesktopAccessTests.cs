// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Clipboard;
using VeyloraRx.Core;
using VeyloraRx.Recovery;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Exercises Windows handoffs, privacy and external settings edits on a private desktop.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Identifies notifications sent by terminal services.</summary>
    private const uint SessionEvent = 0x2B1;

    /// <summary>Verifies the native handoff order, lock redaction and explicit resume.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task AccessAndPrivacy()
    {
        var trace = await SessionTrace(CheckPrivacy);
        await Assert.That(trace).IsEqualTo("tray-focus|revealed|True|False|Closed|0|True|True");
    }

    /// <summary>Ensures that a locked session never leaves the native taskbar hidden.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task LockDuringTakeover()
    {
        var trace = await SessionTrace(CheckLock);
        await Assert.That(trace).IsEqualTo("True|False|revealed");
    }

    /// <summary>Checks search, current values and the two power states.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task PerformancePanel()
    {
        var trace = await SessionTrace(CheckPerformance);
        await Assert.That(trace).IsEqualTo("True|True|True|True");
    }

    /// <summary>Checks a private native command with no system shortcuts sent.</summary>
    /// <returns>Observed control handoff and history transitions.</returns>
    private static List<string> CheckPrivacy()
    {
        using var fixture = new RoutingFixture();
        var model = fixture.Model;
        _ = Call(fixture.Host, "access", "tray-focus");
        fixture.Invoke(model.Rows[0]);
        var trace = new List<string> { fixture.Controls[0], Call(fixture.Host, "status") };
        _ = Call(fixture.Host, "resume");
        model.Save(model.Settings with { ClipboardHistory = true });
        trace.Add(model.History.Add("private").ToString());
        _ = Call(fixture.Host, "clipboard");
        _ = SendMessage(fixture.Bar, SessionEvent, 0x7, 0);
        trace.Add(model.History.Add("blocked").ToString());
        trace.Add(model.State.Page.ToString());
        trace.Add(model.Rows.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
        _ = SendMessage(fixture.Bar, SessionEvent, 0x8, 0);
        trace.Add(model.History.Add("unlocked").ToString());
        trace.Add((model.History.Items[0].Text == "unlocked").ToString());
        return trace;
    }

    /// <summary>Injects session loss after a simulated takeover.</summary>
    /// <returns>Guard observations.</returns>
    private static List<string> CheckLock()
    {
        using var root = new SessionRoot();
        using var probe = new GuardProbe { Ready = true };
        using var recovery = new RecoverySession(probe);
        using var model = new ShellModel(root.Path, root.Path);
        model.Save(model.Settings with { DockAutoHide = true });
        using var host = new Desktop(model, recovery, layout: probe);
        host.Prepare(false);
        _ = Call(host, RevealCommand);
        _ = Call(host, "resume");
        _ = Call(host, "settings");
        var trace = new List<string> { (probe.Hidden && model.Rows.Exists(static row => row.Title == "Auto-hide dock    On")).ToString() };
        _ = SendMessage(FindWindow(HostClass, "VeyloraRx Dock"), PointerMove, 0, 0);
        _ = SendMessage(host.Bar, HealthTick, 0, 0);
        _ = SendMessage(host.Bar, SessionEvent, 0x7, 0);
        trace.Add(probe.Hidden.ToString());
        trace.Add(Call(host, "status"));
        return trace;
    }

    /// <summary>Renders synthetic samples into native list rows.</summary>
    /// <returns>Presence of expected performance readings.</returns>
    private static List<string> CheckPerformance()
    {
        using var fixture = new RoutingFixture();
        var model = fixture.Model;
        const int Reading = 42;
        model.Samples.Add(new(Reading, Reading, -1, false));
        _ = SendMessage(fixture.Bar, CommandMessage, (nuint)ShellPage.Performance, 0);
        var trace = new List<string> { model.Rows[^1].Title.Contains("No reading", StringComparison.Ordinal).ToString() };
        model.Samples.Add(new(Reading, Reading, Reading, true));
        model.Project();
        trace.Add(model.Rows[^1].Title.Contains("Connected", StringComparison.Ordinal).ToString());
        trace.Add(model.Rows[1].Title.Contains("42%", StringComparison.Ordinal).ToString());
        var count = model.Samples.Count;
        _ = SendMessage(fixture.Bar, HealthTick, 1, 0);
        trace.Add((model.Samples.Count > count).ToString());
        return trace;
    }

    /// <summary>Supplies session transitions without using the user's session.</summary>
    private sealed class UnlockedSession : ISessionNotificationNative
    {
        /// <summary>Gets or sets whether a native query confirms the unlock.</summary>
        internal bool Confirmed { get; set; } = true;

        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public bool Register(nint window) => true;

        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public bool IsSessionUnlocked() => Confirmed;

        /// <inheritdoc/>
        public void Unregister(nint window)
        {
        }
    }
}
