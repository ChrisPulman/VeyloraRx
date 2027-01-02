// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using RecoveryNative = VeyloraRx.Recovery.NativeMethods;

namespace VeyloraRx.Recovery.Tests;

/// <summary>Verifies the guard's withdrawal acknowledgement with isolated windows.</summary>
public partial class PrivateDesktopTests
{
    /// <summary>Verifies that the completion event reports observed withdrawal.</summary>
    /// <param name="polls">Checks that report a still-visible host.</param>
    /// <param name="success">Whether withdrawal occurs by the deadline.</param>
    /// <returns>Asynchronous guard assertions.</returns>
    [Test]
    [Arguments(0, true)]
    [Arguments(3, true)]
    [Arguments(RecoveryConstants.VisibilityAttempts, true)]
    [Arguments(RecoveryConstants.VisibilityAttempts + 1, false)]
    public async Task WithdrawalAcknowledgement(int polls, bool success)
    {
        using var scenario = new GuardScenario { VisiblePolls = polls };
        scenario.OnWait = scenario.ObserveCompletion;
        var status = RecoveryGuard.Run(Environment.ProcessId, 1, 0x8001, scenario.Token, scenario.Operations);
        await Assert.That(status).IsEqualTo(success ? 0 : 1);
        await Assert.That(scenario.Completion!.WaitOne(0)).IsEqualTo(success);
        await Assert.That(scenario.Released).IsTrue();
        await Assert.That(scenario.Withdrawals).IsEqualTo(1);
        await Assert.That(scenario.Unregistrations).IsEqualTo(1);
        await Assert.That(scenario.Delays).IsEqualTo(Math.Min(polls, RecoveryConstants.VisibilityAttempts));
        await Assert.That(scenario.VisibilityChecks).IsEqualTo(scenario.Delays + 1);
    }

    /// <summary>Queues withdrawal on a stalled thread and checks the private popup tree after it pumps.</summary>
    /// <returns>Asynchronous visibility assertions.</returns>
    [Test]
    public async Task WithdrawalWaitsForWindowThread()
    {
        const uint AllAccess = 0x10000000;
        var desktop = NativeMethods.CreateDesktop($"VeyloraRxTest{Guid.NewGuid():N}", null, 0, 0, AllAccess, 0);
        try
        {
            var result = await Task.Factory.StartNew(static state => InspectStalledThread((nint)state!), desktop, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            await Assert.That(result).IsEqualTo("True|True|True|True|True|True");
        }
        finally
        {
            _ = NativeMethods.CloseDesktop(desktop);
        }
    }

    /// <summary>Checks delayed hides without changing the test runner's interactive desktop.</summary>
    /// <param name="desktop">Test-owned desktop.</param>
    /// <returns>Visibility observations.</returns>
    private static string InspectStalledThread(nint desktop)
    {
        const int Timeout = 5000;
        if (desktop == 0 || !NativeMethods.SetThreadDesktop(desktop))
        {
            return "No private desktop";
        }

        using var ready = new ManualResetEventSlim();
        using var resume = new ManualResetEventSlim();
        nint root = 0;
        var outcome = string.Empty;
        var worker = new Thread(() =>
        {
            if (NativeMethods.SetThreadDesktop(desktop))
            {
                outcome = PumpPopups(ready, resume, ref root);
            }
        });
        worker.Start();
        var process = Environment.ProcessId;
        var initial = ready.Wait(Timeout) && root != 0 && !RecoveryNative.HostWithdrawn(root, process);
        RecoveryNative.ReleaseAppBars(root, process + 1);
        RecoveryNative.RemoveStrip(root, process + 1);
        RecoveryNative.WithdrawHost(root, process + 1);
        var unrelated = RecoveryNative.HostWithdrawn(root, process + 1) && RecoveryNative.IsWindowVisible(root);
        RecoveryNative.WithdrawHost(root, process);
        var pending = !RecoveryNative.HostWithdrawn(root, process);
        resume.Set();
        worker.Join();
        return $"{initial}|{unrelated}|{pending}|{outcome}|{RecoveryNative.HostWithdrawn(root, process)}";
    }

    /// <summary>Creates the host, nested dock, unrelated popup and non-shell dialog.</summary>
    /// <param name="ready">Signals when the windows can be inspected.</param>
    /// <param name="resume">Allows the UI to process queued operations.</param>
    /// <param name="root">Borrowed primary bar.</param>
    /// <returns>Final visibility observations.</returns>
    private static string PumpPopups(ManualResetEventSlim ready, ManualResetEventSlim resume, ref nint root)
    {
        const uint Popup = 0x90000000;
        const int Timeout = 5000;
        static nint PopupWindow(nint parent, string kind = "STATIC") =>
            NativeMethods.CreateWindowEx(0, kind, string.Empty, Popup, 0, 0, 1, 1, parent, 0, 0, 0);
        const uint StripFlags = 0x08000088;
        root = NativeMethods.CreateWindowEx(StripFlags, "STATIC", string.Empty, Popup, 0, 0, 1, 1, 0, 0, 0, 0);
        var second = PopupWindow(root);
        var dock = PopupWindow(second);
        var panel = PopupWindow(root);
        var independent = PopupWindow(0);
        var dialog = PopupWindow(root, "BUTTON");
        try
        {
            RecoveryNative.RaiseVisible(root);
            ready.Set();
            _ = resume.Wait(Timeout);
            _ = RecoveryNative.PeekMessage(out _, 0, 0, 0, 1);
            var hidden = second != 0 && panel != 0 && dock != 0 && RecoveryNative.HostWithdrawn(root, Environment.ProcessId)
                && !RecoveryNative.IsWindowVisible(root) && !RecoveryNative.IsWindowVisible(second)
                && !RecoveryNative.IsWindowVisible(dock) && !RecoveryNative.IsWindowVisible(panel);
            RecoveryNative.RaiseVisible(root);
            RecoveryNative.RemoveReservations(root, Environment.ProcessId);
            var retained = !RecoveryNative.IsWindowVisible(root) && RecoveryNative.IsWindowVisible(independent) && RecoveryNative.IsWindowVisible(dialog);
            return $"{hidden}|{retained}";
        }
        finally
        {
            _ = NativeMethods.DestroyWindow(independent);
            _ = NativeMethods.DestroyWindow(root);
        }
    }
}
