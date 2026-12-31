// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Recovery;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Exercises recovery before shell construction and timer registration.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Checks takeover cannot start with an unresolved journal or absent watchdog tick.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task StartupSafetyGates()
    {
        var result = await SessionTrace(ProbeStartupGates);
        await Assert.That(result).IsEqualTo("0|True|0|True|True|True");
    }

    /// <summary>Checks a second safe launch withdraws an existing guarded host.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task SecondSafeLaunchRevealsWindows()
    {
        var result = await SessionTrace(ProbeSafeLaunch);
        await Assert.That(result).IsEqualTo("takeover|True|revealed|True|True");
    }

    /// <summary>Verifies recovery can interrupt an owner that has no window or guard yet.</summary>
    /// <param name="command">Independent recovery command.</param>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    [Arguments("--restore")]
    [Arguments("--safe")]
    public async Task RecoveryBeforeWindowCreation(string command)
    {
        var result = await SessionTrace(() =>
        {
            using var root = new SessionRoot();
            using var probe = new GuardProbe { Ready = true };
            var options = root.Options(probe);
            var repaired = false;
            probe.DuringRestore = () => repaired = Program.Start([command], options) == 0;
            PostQuitMessage(0);
            var exit = Program.Start([], options);
            return [repaired.ToString(), (exit == 0).ToString(), (probe.Armed == 0).ToString(), (!probe.Hidden).ToString()];
        });
        await Assert.That(result).IsEqualTo("True|True|True|True");
    }

    /// <summary>Exercises reveal during startup, mutation and a lost window notification.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task RevealWinsUntilExplicitResume()
    {
        var result = await SessionTrace(InterruptActivation);
        await Assert.That(result).IsEqualTo("revealed|True|revealed|True|takeover|revealed|True");
    }

    /// <summary>Preserves the visible retry control until an explicit rearm succeeds.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task FailedResumeCanBeRetriedWithoutAnotherReveal()
    {
        var result = await SessionTrace(static () =>
        {
            const int Attempts = 2;
            using var root = new SessionRoot();
            using var probe = new GuardProbe { Ready = true };
            using var recovery = new RecoverySession(probe);
            using var model = new ShellModel(root.Path, root.Path);
            using var host = new Desktop(model, recovery, layout: probe);
            host.Prepare(false);
            _ = Call(host, RevealCommand);
            probe.Ready = false;
            var trace = new List<string>();
            for (var attempt = 0; attempt < Attempts; attempt++)
            {
                _ = Call(host, ResumeCommand);
                trace.Add(Call(host, StatusCommand));
                trace.Add((!probe.Hidden && probe.Reserved.Count == 0 && IsWindowVisible(host.ResumeWindow) != 0 && IsWindowVisible(host.Bar) == 0).ToString());
            }

            probe.Ready = true;
            _ = Call(host, ResumeCommand);
            trace.Add(Call(host, StatusCommand));
            trace.Add((probe.Hidden && probe.Reserved.Count >= 2 && IsWindowVisible(host.ResumeWindow) == 0).ToString());
            return trace;
        });
        await Assert.That(result).IsEqualTo("revealed|True|revealed|True|takeover|True");
    }

    /// <summary>Resumes safe and alongside surfaces while preserving native Windows access.</summary>
    /// <param name="safe">Whether startup disallows takeover.</param>
    /// <param name="takeover">Configured startup mode.</param>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    [Arguments(true, true)]
    [Arguments(false, false)]
    public async Task ResumeWithoutTakeoverKeepsWindowsAvailable(bool safe, bool takeover)
    {
        var result = await SessionTrace(() =>
        {
            using var root = new SessionRoot();
            using var probe = new GuardProbe { Ready = true };
            using var recovery = new RecoverySession(probe);
            using var model = new ShellModel(root.Path, root.Path);
            model.Save(model.Settings with { Takeover = takeover });
            using var host = new Desktop(model, recovery, layout: probe);
            host.Prepare(safe);
            _ = Call(host, RevealCommand);
            _ = Call(host, ResumeCommand);
            return
            [
                Call(host, StatusCommand),
                (!probe.Hidden && probe.Armed == 0 && probe.Reserved.Count == 0).ToString(),
                (IsWindowVisible(host.ResumeWindow) == 0 && IsWindowVisible(host.Bar) != 0).ToString(),
            ];
        });
        await Assert.That(result).IsEqualTo("alongside|True|True");
    }

    /// <summary>Drives fake platform failures through the private message loop.</summary>
    /// <returns>Recovery and launch observations.</returns>
    private static List<string> ProbeStartupGates()
    {
        using var root = new SessionRoot();
        using var probe = new GuardProbe();
        var options = root.Options(probe);
        PostQuitMessage(0);
        var exit = Program.Start([], options);
        var trace = new List<string> { exit.ToString(System.Globalization.CultureInfo.InvariantCulture), (probe.Armed == 0).ToString() };
        probe.Ready = true;
        using var session = new RecoverySession(probe);
        using var model = new ShellModel(root.Path, root.Path);
        using var host = new Desktop(model, session, layout: probe) { StartTicks = static _ => false, IndexOptions = options.Index, CommandEndpoint = options.Endpoint };
        PostQuitMessage(0);
        trace.Add(host.Run(false).ToString(System.Globalization.CultureInfo.InvariantCulture));
        trace.Add((probe.Armed == 0).ToString());
        trace.Add((model.Alerts.Count > 0).ToString());
        trace.Add((!probe.Hidden).ToString());
        return trace;
    }

    /// <summary>Exercises existing session dispatch without touching the signed-in desktop.</summary>
    /// <returns>State before and after the second invocation.</returns>
    private static List<string> ProbeSafeLaunch()
    {
        using var root = new SessionRoot();
        using var probe = new GuardProbe { Ready = true };
        var options = root.Options(probe);
        using var instance = new Mutex(false, options.InstanceName);
        using var session = new RecoverySession(probe);
        using var model = new ShellModel(root.Path, root.Path);
        using var host = new Desktop(model, session, layout: probe);
        host.Prepare(false);
        _ = Call(host, RevealCommand);
        _ = Call(host, ResumeCommand);
        var trace = new List<string> { Call(host, StatusCommand), (Program.Start(["--safe"], options) == 0).ToString() };
        trace.Add(Call(host, StatusCommand));
        trace.Add((!probe.Hidden && probe.Reserved.Count == 0).ToString());
        probe.Ready = false;
        trace.Add((Program.Start(["--safe"], options) == 1).ToString());
        return trace;
    }

    /// <summary>Uses a private event to control the precise activation boundary.</summary>
    /// <returns>Mode, visibility and appbar observations.</returns>
    private static List<string> InterruptActivation()
    {
        const string Status = StatusCommand;
        const string Resume = ResumeCommand;
        using var root = new SessionRoot();
        using var request = new ManualResetEvent(false);
        using var probe = new GuardProbe { Ready = true, DuringArm = () => request.Set() };
        using var recovery = new RecoverySession(probe);
        using var model = new ShellModel(root.Path, root.Path);
        using var host = new Desktop(model, recovery, layout: probe) { RevealRequest = request };
        host.Prepare(false);
        _ = Call(host, RevealCommand);
        _ = Call(host, Resume);
        var trace = new List<string> { Call(host, Status), (!probe.Hidden && probe.Reserved.Count == 0).ToString() };
        probe.DuringArm = null;
        probe.DuringHide = () => request.Set();
        _ = Call(host, Resume);
        trace.Add(Call(host, Status));
        trace.Add((!probe.Hidden && probe.Reserved.Count == 0).ToString());
        probe.DuringHide = null;
        _ = Call(host, Resume);
        trace.Add(Call(host, Status));
        _ = request.Set();
        _ = SendMessage(host.Bar, HealthTick, 0, 0);
        _ = SendMessage(host.Bar, HealthTick, 0, 0);
        trace.Add(Call(host, Status));
        trace.Add((!probe.Hidden && probe.Reserved.Count == 0).ToString());
        return trace;
    }
}
