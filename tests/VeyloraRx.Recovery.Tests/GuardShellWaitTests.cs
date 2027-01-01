// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Recovery.Tests;

/// <summary>Exercises guard retirement while primary taskbar discovery is waiting.</summary>
public sealed class GuardShellWaitTests
{
    /// <summary>Releases all host handles while the guard enumerates its first taskbar.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task RevealDuringDiscovery()
    {
        using var scenario = new GuardScenario { CancelDiscovery = true, WindowSurvives = false };
        using var ready = EventWaitHandle.OpenExisting($"Local\\VeyloraRx.Ready.{scenario.Token}");
        var status = RecoveryGuard.Run(Environment.ProcessId, 1, 0x8001, scenario.Token, scenario.Operations);
        await Assert.That(status).IsEqualTo(0);
        await Assert.That(ready.WaitOne(0)).IsFalse();
        await Assert.That(scenario.Polls).IsEqualTo(0);
        await Assert.That(scenario.Unregistrations).IsEqualTo(1);
        await Assert.That(scenario.Withdrawals).IsEqualTo(1);
        await Assert.That(File.Exists(scenario.Path)).IsFalse();
    }

    /// <summary>Allows disposal or replacement to finish while the previous guard waits for the shell.</summary>
    /// <param name="resume">Whether to acquire a replacement guard instead of disposing the platform.</param>
    /// <returns>Worker completion and assertions.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Exit_YieldsDuringPrimaryDiscovery(bool resume)
    {
        using var scenario = new RecoveryScenario { PrimaryVisible = false };
        using var session = new RecoverySession(scenario.Platform);
        await Assert.That(session.Begin(1, 0x8001)).IsTrue();
        scenario.JournalPlatform.ReplacedHandle = 1;
        using var waiting = new ManualResetEventSlim();
        using var proceed = new ManualResetEventSlim();
        const int TimeoutSeconds = 5;
        var timeout = TimeSpan.FromSeconds(TimeoutSeconds);
        var polls = 0;
        var released = false;
        scenario.OnDelay = () =>
        {
            polls++;
            waiting.Set();
            released = proceed.Wait(timeout);
        };
        var first = scenario.Guard;
        var worker = Task.Run(() => scenario.Platform.GuardExited(first, EventArgs.Empty));
        byte[]? journal = null;
        try
        {
            await Assert.That(waiting.Wait(timeout)).IsTrue();
            scenario.PrimaryVisible = true;
            session.Reveal();
            if (resume)
            {
                scenario.JournalPlatform.ReplacedHandle = -1;
                await Assert.That(session.Resume()).IsTrue();
                journal = await File.ReadAllBytesAsync(scenario.Path);
            }
            else
            {
                scenario.Platform.Dispose();
            }

            // The retired worker must not spend the remaining poll budget on the next guard.
            scenario.PrimaryVisible = false;
        }
        finally
        {
            proceed.Set();
            await worker.WaitAsync(timeout);
        }

        scenario.PrimaryVisible = true;
        await Assert.That(polls).IsEqualTo(1);
        await Assert.That(released).IsTrue();
        await Assert.That(File.Exists(scenario.Path)).IsEqualTo(resume);
        if (!resume)
        {
            return;
        }

        var current = await File.ReadAllBytesAsync(scenario.Path);
        await Assert.That(current.SequenceEqual(journal!)).IsTrue();
        await Assert.That(session.HasGuardLease).IsTrue();
    }
}
