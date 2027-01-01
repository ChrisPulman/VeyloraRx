// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace VeyloraRx.Recovery.Tests;

/// <summary>Checks the guard startup wait with private events and test-owned processes.</summary>
public sealed class GuardReadyTests
{
    /// <summary>Allows native waits to remain blocked until the test signals them.</summary>
    private const uint NativeDeadline = 30_000;

    /// <summary>Limits how long an incorrectly blocked test can wait for a signal.</summary>
    private static readonly TimeSpan AssertionDeadline = TimeSpan.FromSeconds(10);

    /// <summary>Tests ready, timeout, revocation and reveal combinations without changing the desktop.</summary>
    /// <param name="readySignaled">Whether the guard has signaled readiness.</param>
    /// <param name="releaseSignaled">Whether the guard has revoked its lease.</param>
    /// <param name="includeReveal">Whether a reveal event is supplied.</param>
    /// <param name="revealSignaled">Whether the reveal event is signaled.</param>
    /// <param name="expected">Whether startup may continue.</param>
    /// <returns>A task representing the asynchronous assertions.</returns>
    [Test]
    [Arguments(false, false, false, false, false)]
    [Arguments(true, false, false, false, true)]
    [Arguments(true, true, false, false, false)]
    [Arguments(false, true, false, false, false)]
    [Arguments(true, false, true, false, true)]
    [Arguments(true, false, true, true, false)]
    [Arguments(false, false, true, true, false)]
    [Arguments(true, true, true, true, false)]
    public async Task ReadyAndRecoverySignals(bool readySignaled, bool releaseSignaled, bool includeReveal, bool revealSignaled, bool expected)
    {
        using var process = Process.GetCurrentProcess();
        using var release = new EventWaitHandle(releaseSignaled, EventResetMode.ManualReset);
        using var ready = new EventWaitHandle(readySignaled, EventResetMode.ManualReset);
        using var reveal = new EventWaitHandle(revealSignaled, EventResetMode.ManualReset);

        var result = NativeMethods.WaitForGuardReady(process.SafeHandle, release, ready, includeReveal ? reveal : null, 0);

        await Assert.That(result).IsEqualTo(expected);
        await Assert.That(release.WaitOne(0)).IsEqualTo(releaseSignaled);
        await Assert.That(ready.WaitOne(0)).IsEqualTo(readySignaled);
        await Assert.That(reveal.WaitOne(0)).IsEqualTo(revealSignaled);
    }

    /// <summary>Preserves a reveal request across repeated waits until its owner resets it.</summary>
    /// <returns>A task representing the asynchronous assertions.</returns>
    [Test]
    public async Task RevealRemainsLatchedUntilReset()
    {
        using var process = Process.GetCurrentProcess();
        using var release = new EventWaitHandle(false, EventResetMode.ManualReset);
        using var ready = new EventWaitHandle(true, EventResetMode.ManualReset);
        using var reveal = new EventWaitHandle(true, EventResetMode.ManualReset);

        await Assert.That(NativeMethods.WaitForGuardReady(process.SafeHandle, release, ready, reveal, 0)).IsFalse();
        await Assert.That(NativeMethods.WaitForGuardReady(process.SafeHandle, release, ready, reveal, 0)).IsFalse();
        await Assert.That(reveal.WaitOne(0)).IsTrue();
        _ = reveal.Reset();
        await Assert.That(NativeMethods.WaitForGuardReady(process.SafeHandle, release, ready, reveal, 0)).IsTrue();
    }

    /// <summary>A recovery signal wakes a wait that has not received a readiness event.</summary>
    /// <param name="external">Whether the independent reveal event is signaled.</param>
    /// <returns>A task representing the asynchronous assertions.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RecoveryWakesWaitingGuard(bool external)
    {
        using var process = Process.GetCurrentProcess();
        using var release = new EventWaitHandle(false, EventResetMode.ManualReset);
        using var ready = new EventWaitHandle(false, EventResetMode.ManualReset);
        using var reveal = new EventWaitHandle(false, EventResetMode.ManualReset);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var wait = Task.Run(() =>
        {
            entered.SetResult();
            return NativeMethods.WaitForGuardReady(process.SafeHandle, release, ready, reveal, NativeDeadline);
        });

        try
        {
            await entered.Task.WaitAsync(AssertionDeadline);
            _ = (external ? reveal : release).Set();
            await Assert.That(await wait.WaitAsync(AssertionDeadline)).IsFalse();
            await Assert.That((external ? reveal : release).WaitOne(0)).IsTrue();
        }
        finally
        {
            _ = release.Set();
            await wait.WaitAsync(AssertionDeadline);
        }
    }

    /// <summary>Checks that a reveal wins on either side of the native readiness acknowledgement.</summary>
    /// <param name="early">Signal before readiness or during the post-ready identity check.</param>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task RevealPreventsGuardAdmission(bool early)
    {
        using var request = new ManualResetEvent(false);
        void Signal() => _ = request.Set();
        using var scenario = new RecoveryScenario { BeforeReady = early ? Signal : null };
        scenario.JournalPlatform.OnMatch = early ? null : Signal;
        using var session = new RecoverySession(scenario.Platform);
        await Assert.That(session.Begin(1, 0x8001, request)).IsFalse();
        await Assert.That(request.WaitOne(0)).IsTrue();
        await Assert.That(scenario.IdentityChecks).IsEqualTo(early ? 0 : 1);
        await Assert.That(scenario.JournalPlatform.Calls).IsEqualTo(string.Empty);
        await Assert.That(File.Exists(scenario.Path)).IsFalse();
        await Assert.That(scenario.Withdrawals).IsEqualTo(1);
    }

    /// <summary>Checks the default adapter with a live process and a manual acknowledgement.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task DefaultWaitAcceptsOnlyLiveReadiness()
    {
        using var guard = Process.GetCurrentProcess();
        using var release = new ManualResetEvent(false);
        using var ready = new ManualResetEvent(true);
        var operations = RecoveryNativeOperations.Default;
        await Assert.That(operations.AwaitGuard(guard, release, ready, null)).IsTrue();
        _ = release.Set();
        await Assert.That(operations.AwaitGuard(guard, release, ready, null)).IsFalse();
    }

    /// <summary>An exited guard wins over readiness and wakes a blocked startup wait.</summary>
    /// <returns>A task representing the asynchronous assertions.</returns>
    [Test]
    public async Task GuardExitWakesWaitAndBeatsReady()
    {
        using var child = Process.Start(RecoveryChild.Create())!;
        await using var input = child.StandardInput;
        await RecoveryChild.WaitUntilReady(child);
        using var release = new EventWaitHandle(false, EventResetMode.ManualReset);
        using var ready = new EventWaitHandle(false, EventResetMode.ManualReset);
        using var reveal = new EventWaitHandle(false, EventResetMode.ManualReset);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var wait = Task.Run(() =>
        {
            entered.SetResult();
            return NativeMethods.WaitForGuardReady(child.SafeHandle, release, ready, reveal, NativeDeadline);
        });

        try
        {
            await entered.Task.WaitAsync(AssertionDeadline);
            await input.WriteLineAsync("release");
            await Assert.That(await wait.WaitAsync(AssertionDeadline)).IsFalse();
            await child.WaitForExitAsync().WaitAsync(AssertionDeadline);
            _ = ready.Set();
            await Assert.That(NativeMethods.WaitForGuardReady(child.SafeHandle, release, ready, reveal, 0)).IsFalse();
            await Assert.That(ready.WaitOne(0)).IsTrue();
        }
        finally
        {
            _ = release.Set();
            await wait.WaitAsync(AssertionDeadline);
        }
    }
}
