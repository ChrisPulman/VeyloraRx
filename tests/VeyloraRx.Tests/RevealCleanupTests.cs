// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Recovery;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Exercises recovery when appbar removal fails or reenters the host.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Restores taskbar access before the native dispatch failure exits the pump.</summary>
    /// <param name="layout">Whether the failure begins during layout negotiation.</param>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task CleanupReturnsWindowsBeforeExit(bool layout)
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
            probe.DuringRemove = static () => throw new InvalidOperationException("Removal failed");
            _ = SendMessage(host.Bar, layout ? ApplyLayout : Desktop.RevealMessage, 0, 0);
            var restored = !probe.Hidden && !recovery.IsActive && probe.Reserved.Count == 0 && IsWindowVisible(host.Bar) == 0;
            return [restored.ToString(), host.Pump().ToString(System.Globalization.CultureInfo.InvariantCulture)];
        });
        await Assert.That(trace).IsEqualTo("True|1");
    }

    /// <summary>Retires the windows and reports both edges of both monitors.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task CleanupAttemptsAllDisplays()
    {
        var trace = await SessionTrace(static () =>
        {
            using var root = new SessionRoot();
            using var probe = new GuardProbe { Ready = true };
            using var recovery = new RecoverySession(probe);
            using var model = new ShellModel(root.Path, root.Path);
            model.Save(model.Settings with { Displays = "All" });
            var host = new Desktop(model, recovery, layout: probe) { EnumerateDisplays = static () => [FixtureScreens().Primary, FixtureScreens().Secondary] };
            try
            {
                using (host)
                {
                    host.Prepare(false);
                    _ = Call(host, RevealCommand);
                    _ = Call(host, ResumeCommand);
                    probe.DuringRemove = () =>
                    {
                        _ = SendMessage(host.Bar, ApplyLayout, 0, 0);
                        throw new InvalidOperationException("Removal failed");
                    };
                }
            }
            catch (AggregateException errors)
            {
                return [errors.InnerExceptions.Count.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    (!probe.Hidden && probe.Registered == errors.InnerExceptions.Count && probe.Reserved.Count == 0 && host.Bar == 0).ToString()];
            }

            return ["Missing errors"];
        });
        await Assert.That(trace).IsEqualTo("4|True");
    }

    /// <summary>Ignores stale and nested activation but permits an explicit later retry.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task CleanupBlocksReentrantResume()
    {
        const int ResumeCommandId = 101;
        var trace = await SessionTrace(static () =>
        {
            using var root = new SessionRoot();
            using var probe = new GuardProbe { Ready = true };
            using var recovery = new RecoverySession(probe);
            using var model = new ShellModel(root.Path, root.Path);
            using var host = new Desktop(model, recovery, layout: probe);
            host.Prepare(false);
            _ = Call(host, RevealCommand);
            _ = Call(host, ResumeCommand);
            var registrations = probe.Registered;
            _ = SendMessage(host.ResumeWindow, 0x111, ResumeCommandId, 0);
            probe.DuringRemove = () =>
            {
                probe.DuringRemove = null;
                _ = SendMessage(host.Bar, Desktop.RevealMessage, 0, 0);
                _ = SendMessage(host.ResumeWindow, 0x111, ResumeCommandId, 0);
            };
            _ = Call(host, RevealCommand);
            var released = !probe.Hidden && probe.Reserved.Count == 0 && probe.Registered == registrations;
            _ = Call(host, ResumeCommand);
            return [released.ToString(), (probe.Hidden && probe.Reserved.Count > 0).ToString()];
        });
        await Assert.That(trace).IsEqualTo("True|True");
    }
}
