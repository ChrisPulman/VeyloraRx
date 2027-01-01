// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Ipc;
using VeyloraRx.Recovery;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Exercises synchronous Windows events before recovery owns a guard lease.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Interrupts activation before or during a simulated taskbar mutation.</summary>
    /// <param name="sessionLock">Deliver a lock notification instead of Reveal.</param>
    /// <param name="duringHide">Interrupt the first hide instead of the guard handshake.</param>
    /// <param name="external">Supply the normal session event.</param>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    [Arguments(true, false, true)]
    [Arguments(true, true, true)]
    [Arguments(false, false, true)]
    [Arguments(false, true, true)]
    [Arguments(true, false, false)]
    [Arguments(false, false, false)]
    public async Task ActivationInterruption(bool sessionLock, bool duringHide, bool external)
    {
        var trace = await SessionTrace(() => InterruptHandshake(sessionLock, duringHide, external));
        await Assert.That(trace).IsEqualTo("revealed|True|True|True|True|takeover|True");
    }

    /// <summary>Rejects queued requests during lock and across an unconfirmed unlock.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task ActivationInterruptionRejectsLockedResume()
    {
        Task<IpcResponse>? locked = null;
        Task<IpcResponse>? stale = null;
        var trace = await SessionTrace(() =>
        {
            using var root = new SessionRoot();
            using var probe = new GuardProbe { Ready = true };
            using var recovery = new RecoverySession(probe);
            using var model = new ShellModel(root.Path, root.Path);
            var session = new UnlockedSession();
            using var host = new Desktop(model, recovery, layout: probe) { ObserveSession = (window, history) => new(window, history, session) };
            host.Prepare(false);
            _ = Call(host, RevealCommand);
            _ = Call(host, ResumeCommand);
            _ = SendMessage(host.Bar, SessionEvent, 0x7, 0);
            locked = host.ReceiveAsync(new(1, "locked", ResumeCommand, []), CancellationToken.None).AsTask();
            host.Drain();
            session.Confirmed = false;
            _ = SendMessage(host.Bar, SessionEvent, 0x8, 0);
            _ = Call(host, ResumeCommand);
            var blocked = !probe.Hidden && probe.Armed == 1;
            stale = host.ReceiveAsync(new(1, "stale", ResumeCommand, []), CancellationToken.None).AsTask();
            session.Confirmed = true;
            _ = SendMessage(host.Bar, SessionEvent, 0x8, 0);
            host.Drain();
            var waiting = Call(host, StatusCommand);
            _ = Call(host, ResumeCommand);
            return [blocked.ToString(), waiting, Call(host, StatusCommand)];
        });
        await Assert.That(trace).IsEqualTo("True|revealed|takeover");
        await Assert.That((await locked!).Error?.Code).IsEqualTo("superseded");
        await Assert.That((await stale!).Error?.Code).IsEqualTo("superseded");
    }

    /// <summary>Checks a non-lock session change also interrupts an uncommitted handshake.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task ActivationInterruptionDuringDisconnect()
    {
        var trace = await SessionTrace(static () =>
        {
            using var root = new SessionRoot();
            using var probe = new GuardProbe { Ready = true };
            using var recovery = new RecoverySession(probe);
            using var model = new ShellModel(root.Path, root.Path);
            using var host = new Desktop(model, recovery, layout: probe);
            host.Prepare(false);
            _ = Call(host, RevealCommand);
            probe.DuringArm = () => _ = SendMessage(host.Bar, SessionEvent, 0x4, 0);
            _ = Call(host, ResumeCommand);
            return [Call(host, StatusCommand), (!probe.Hidden && probe.Registered == 0).ToString()];
        });
        await Assert.That(trace).IsEqualTo("revealed|True");
    }

    /// <summary>Injects an owner-thread interruption and verifies recovery before retrying.</summary>
    /// <param name="sessionLock">Interrupt with a lock.</param>
    /// <param name="duringHide">Inject during mutation.</param>
    /// <param name="external">Pass an external event.</param>
    /// <returns>Mode, ownership and retry observations.</returns>
    private static List<string> InterruptHandshake(bool sessionLock, bool duringHide, bool external)
    {
        const int ResumeCommandId = 101;
        using var root = new SessionRoot();
        using var request = new ManualResetEvent(false);
        using var probe = new GuardProbe { Ready = true };
        using var recovery = new RecoverySession(probe);
        using var model = new ShellModel(root.Path, root.Path);
        using var host = new Desktop(model, recovery, layout: probe)
        {
            RevealRequest = external ? request : null,
            ObserveSession = static (window, history) => new(window, history, new UnlockedSession()),
        };
        host.Prepare(false);
        _ = Call(host, RevealCommand);
        var hides = 0;
        void Interrupt()
        {
            probe.DuringArm = null;
            if (sessionLock)
            {
                _ = SendMessage(host.Bar, SessionEvent, 0x7, 0);
            }
            else
            {
                _ = SendMessage(host.Bar, Desktop.RevealMessage, 0, 0);
            }

            _ = SendMessage(host.ResumeWindow, 0x111, ResumeCommandId, 0);
        }

        probe.DuringArm = duringHide ? null : Interrupt;
        probe.DuringHide = () =>
        {
            hides++;
            probe.DuringHide = null;
            if (duringHide)
            {
                Interrupt();
            }
        };
        _ = Call(host, ResumeCommand);
        var mode = Call(host, StatusCommand);
        var untouched = hides == (duringHide ? 1 : 0);
        var restored = !recovery.IsActive && !probe.Hidden && probe.Registered == 0;
        if (sessionLock)
        {
            _ = Call(host, ResumeCommand);
            _ = SendMessage(host.ResumeWindow, 0x111, ResumeCommandId, 0);
            _ = SendMessage(host.Bar, SessionEvent, 0x8, 0);
        }

        var waiting = probe.Armed == 1 && !probe.Hidden && IsWindowVisible(host.ResumeWindow) != 0;
        _ = Call(host, ResumeCommand);
        return [mode, untouched.ToString(), restored.ToString(), waiting.ToString(), (!request.WaitOne(0)).ToString(), Call(host, StatusCommand), probe.Hidden.ToString()];
    }
}
