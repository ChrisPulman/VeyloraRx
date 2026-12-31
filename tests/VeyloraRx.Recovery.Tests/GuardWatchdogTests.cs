// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace VeyloraRx.Recovery.Tests;

/// <summary>Exercises deterministic watchdog decisions without registering a global shortcut.</summary>
public class GuardWatchdogTests
{
    /// <summary>Emergency delivery bypasses the normal probe cadence.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EmergencyIsImmediate()
    {
        var watchdog = new GuardWatchdog();
        await Assert.That(watchdog.ProbeDue).IsFalse();
        await Assert.That(watchdog.Observe(true, true)).IsTrue();
    }

    /// <summary>Only sustained failed probes trigger recovery and a healthy probe clears the streak.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SustainedStallAndRecoveryReset()
    {
        const int TurnsPerProbe = 10;
        const int FailureProbes = 3;
        var watchdog = new GuardWatchdog();
        for (var probe = 0; probe < FailureProbes - 1; probe++)
        {
            for (var turn = 0; turn < TurnsPerProbe; turn++)
            {
                await Assert.That(watchdog.ProbeDue).IsEqualTo(turn == TurnsPerProbe - 1);
                await Assert.That(watchdog.Observe(false, false)).IsFalse();
            }
        }

        for (var turn = 0; turn < TurnsPerProbe; turn++)
        {
            await Assert.That(watchdog.Observe(true, false)).IsFalse();
        }

        for (var turn = 0; turn < TurnsPerProbe * FailureProbes; turn++)
        {
            await Assert.That(watchdog.Observe(false, false)).IsEqualTo(turn == (TurnsPerProbe * FailureProbes) - 1);
        }
    }
}
