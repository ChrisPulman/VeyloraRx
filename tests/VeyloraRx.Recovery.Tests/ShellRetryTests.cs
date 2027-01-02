// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace VeyloraRx.Recovery.Tests;

/// <summary>Exercises missing shell and transient taskbar failures without launching Explorer.</summary>
public sealed class ShellRetryTests
{
    /// <summary>Waits for a handleless startup and rechecks the shell before retrying.</summary>
    /// <param name="handoff">Whether Windows completes startup at the retry boundary.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task UnconfirmedLaunch(bool handoff)
    {
        const int Grace = 10;
        var polls = 0;
        var boundaryChecks = 0;
        var attempts = new List<int>();
        var shell = false;
        var operations = new RecoveryNativeOperations
        {
            ShellWindow = () =>
            {
                if (polls == Grace)
                {
                    boundaryChecks++;
                    shell |= handoff && boundaryChecks > 1;
                }

                return shell ? 1 : 0;
            },
            PrimaryVisible = () => shell,
            StartProcess = _ =>
            {
                attempts.Add(polls);
                shell = polls == Grace;
                return null;
            },
            Delay = _ => polls++,
        };

        await Assert.That(WindowsRecoveryPlatform.EnsureExplorerAvailable(operations, true)).IsTrue();
        await Assert.That(string.Join(',', attempts)).IsEqualTo(handoff ? "0" : "0,10");
        await Assert.That(polls).IsEqualTo(Grace);
    }

    /// <summary>Retries only transient launch errors, checking for an independent handoff before starting again.</summary>
    /// <param name="error">Win32 launch failure.</param>
    /// <param name="mode">State after the first failed start.</param>
    /// <param name="expected">Expected number of launches.</param>
    /// <param name="waits">Expected waits in the shared recovery budget.</param>
    /// <param name="ready">Expected shell outcome.</param>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    [Arguments(32, "recover", 2, 1, true)]
    [Arguments(33, "external", 1, 1, true)]
    [Arguments(1237, "busy", 7, RecoveryConstants.ExplorerPollCount, false)]
    [Arguments(5, "denied", 1, 0, false)]
    public async Task InterruptedStart(int error, string mode, int expected, int waits, bool ready)
    {
        var launches = 0;
        var delays = 0;
        var shell = false;
        var native = new RecoveryNativeOperations
        {
            ShellWindow = () => shell ? 1 : 0,
            PrimaryVisible = () => shell,
            StartProcess = _ =>
            {
                launches++;
                if (launches == 1 || mode == "busy")
                {
                    throw new System.ComponentModel.Win32Exception(error);
                }

                shell = true;
                return null;
            },
            Delay = _ =>
            {
                delays++;
                shell = mode == "external";
            },
        };
        await Assert.That(WindowsRecoveryPlatform.EnsureExplorerAvailable(native, true)).IsEqualTo(ready);
        await Assert.That(launches).IsEqualTo(expected);
        await Assert.That(delays).IsEqualTo(waits);
    }

    /// <summary>Simulates a busy executable and an independent shell during the retry interval.</summary>
    /// <param name="handoff">Whether Windows restores the shell during the final wait.</param>
    /// <returns>Checks the exact attempt times and the original deadline.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task RepeatedLocksAfterReplay(bool handoff)
    {
        const int Locked = 33;
        const int HandoffPoll = 40;
        const int LastAttempt = 47;
        var attempts = new List<int>();
        var shell = false;
        var polls = 0;
        var operations = new RecoveryNativeOperations
        {
            ShellWindow = () => shell ? 1 : 0,
            PrimaryVisible = () => shell,
            StartProcess = _ =>
            {
                attempts.Add(polls);
                if (polls < LastAttempt)
                {
                    throw new System.ComponentModel.Win32Exception(Locked);
                }

                shell = true;
                return null;
            },
            Delay = _ =>
            {
                polls++;
                shell = handoff && polls == HandoffPoll;
            },
        };
        await Assert.That(WindowsRecoveryPlatform.EnsureExplorerAvailable(operations, true)).IsTrue();
        await Assert.That(string.Join(',', attempts)).IsEqualTo(handoff ? "0,1,3,7,15,31" : "0,1,3,7,15,31,47");
        await Assert.That(polls).IsEqualTo(handoff ? HandoffPoll : LastAttempt);
    }

    /// <summary>Pre-creation failures must leave both process starts available for a failed handoff.</summary>
    /// <returns>Launch order and polling observations.</returns>
    [Test]
    public async Task LockThenEarlyExit()
    {
        const int SharingViolation = 32;
        const int Grace = 10;
        var attempts = new List<int>();
        var polls = 0;
        var shell = false;
        var operations = new RecoveryNativeOperations
        {
            ShellWindow = () => shell ? 1 : 0,
            StartProcess = _ =>
            {
                attempts.Add(polls);
                if (polls == 0)
                {
                    throw new System.ComponentModel.Win32Exception(SharingViolation);
                }

                shell = polls > Grace;
                return Process.GetCurrentProcess();
            },
            WaitForExit = static (_, timeout) => timeout == 0,
            Delay = _ => polls++,
        };
        await Assert.That(WindowsRecoveryPlatform.EnsureExplorerAvailable(operations)).IsTrue();
        await Assert.That(string.Join(',', attempts)).IsEqualTo("0,1,11");
        await Assert.That(polls).IsEqualTo(Grace + 1);
    }

    /// <summary>Checks the grace period, shell handoff race, launcher lifetime and deadline.</summary>
    /// <param name="mode">Simulated process or shell outcome.</param>
    /// <param name="launchCount">Expected process launches.</param>
    /// <param name="ready">Expected final state.</param>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    [Arguments("exit", 2, true)]
    [Arguments("twice", 2, false)]
    [Arguments("handoff", 1, true)]
    [Arguments("running", 1, false)]
    [Arguments("slow", 1, true)]
    public async Task EarlyExit(string mode, int launchCount, bool ready)
    {
        const int Grace = 10;
        var launches = 0;
        var delays = 0;
        var shell = false;
        var nonBlocking = true;
        var checks = 0;
        var operations = new RecoveryNativeOperations
        {
            ShellWindow = () => shell ? 1 : 0,
            StartProcess = _ =>
            {
                launches++;
                shell = mode == "exit" && launches == launchCount;
                return Process.GetCurrentProcess();
            },
            WaitForExit = (process, timeout) =>
            {
                checks++;
                nonBlocking &= process.Id == Environment.ProcessId && timeout == 0 && delays >= Grace;
                shell = mode == "handoff";
                return mode != "running";
            },
            Delay = _ =>
            {
                delays++;
                shell = mode == "slow";
            },
        };
        await Assert.That(WindowsRecoveryPlatform.EnsureExplorerAvailable(operations)).IsEqualTo(ready);
        await Assert.That(launches).IsEqualTo(launchCount);
        await Assert.That(nonBlocking).IsTrue();
        await Assert.That(checks > 0).IsEqualTo(mode != "slow");
        await Assert.That(delays).IsEqualTo(mode switch
        {
            "exit" or "handoff" => Grace,
            "slow" => 1,
            _ => RecoveryConstants.ExplorerPollCount,
        });
    }

    /// <summary>Requires evidence of exit before another launch and keeps checking for a shell during backoff.</summary>
    /// <param name="mode">How the simulated process and desktop respond.</param>
    /// <param name="expectedChecks">Poll numbers for process queries.</param>
    /// <param name="expectedPolls">Delays consumed from the shared budget.</param>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    [Arguments("during", "10", 10)]
    [Arguments("later", "10,11", 12)]
    [Arguments("exited", "10,11", 11)]
    [Arguments("denied", "10,11,13,17,25,41", RecoveryConstants.ExplorerPollCount)]
    public async Task UnreadableLauncher(string mode, string expectedChecks, int expectedPolls)
    {
        const int Denied = 5;
        const int Relaunched = 2;
        var checks = new List<int>();
        var launches = 0;
        var polls = 0;
        var shell = false;
        var nonBlocking = true;
        var operations = new RecoveryNativeOperations
        {
            ShellWindow = () => shell ? 1 : 0,
            PrimaryVisible = () => shell,
            StartProcess = _ =>
            {
                launches++;
                shell = launches > 1;
                return Process.GetCurrentProcess();
            },
            WaitForExit = (process, timeout) =>
            {
                checks.Add(polls);
                nonBlocking &= timeout == 0 && process.Id == Environment.ProcessId;
                if (mode == "exited" && checks.Count > 1)
                {
                    return true;
                }

                shell = mode == "during";
                throw new System.ComponentModel.Win32Exception(Denied);
            },
            Delay = _ =>
            {
                polls++;
                shell = mode == "later" && polls == expectedPolls;
            },
        };

        var ready = WindowsRecoveryPlatform.EnsureExplorerAvailable(operations, true);
        await Assert.That(ready).IsEqualTo(mode != "denied");
        await Assert.That(nonBlocking).IsTrue();
        await Assert.That(launches).IsEqualTo(mode == "exited" ? Relaunched : 1);
        await Assert.That(string.Join(',', checks)).IsEqualTo(expectedChecks);
        await Assert.That(polls).IsEqualTo(expectedPolls);
    }

    /// <summary>Verifies cold replay checks the owner again before retrying a failed show.</summary>
    /// <param name="mode">Change injected between recovery passes.</param>
    /// <returns>Journal and visibility assertions.</returns>
    [Test]
    [Arguments("retry")]
    [Arguments("live")]
    [Arguments("failure")]
    public async Task ColdShow(string mode)
    {
        using var scenario = new GuardScenario();
        var platform = scenario.Platform;
        var owner = new RecoveryOwner(1, 1, 0);
        await Assert.That(scenario.Journal.Prepare(owner, [new(1, owner, false)])).IsTrue();
        platform.Success = false;
        var waited = 0;
        void Delay(int milliseconds)
        {
            waited += milliseconds;
            platform.OwnerAlive = mode == "live";
            platform.Success = mode != "failure";
        }

        var operations = new RecoveryNativeOperations { Delay = Delay };
        var result = scenario.Journal.RecoverShell(platform, operations);
        await Assert.That(waited).IsEqualTo(RecoveryConstants.PollMilliseconds);
        await Assert.That(platform.Calls).IsEqualTo(mode == "live" ? "R" : "RR");
        await Assert.That(File.Exists(scenario.Path)).IsEqualTo(mode != "retry");
        await Assert.That(result).IsEqualTo(mode switch
        {
            "retry" => ReplayResult.Complete,
            "live" => ReplayResult.Denied,
            _ => ReplayResult.Pending,
        });
    }
}
