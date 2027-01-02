// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Diagnostics;

namespace VeyloraRx.Recovery.Tests;

/// <summary>Exercises missing-shell policy through replaceable native boundaries without starting Explorer.</summary>
public class ExplorerAvailabilityTests
{
    /// <summary>Rejects a taskbar probe when the shell changes during that probe.</summary>
    /// <param name="change">How the simulated shell changes during each primary probe.</param>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    [Arguments("once")]
    [Arguments("always")]
    [Arguments("lost")]
    public async Task ShellChangesDuringPrimaryProbe(string change)
    {
        const int StableProbe = 2;
        const int ReplacementHandle = 2;
        var shell = (nint)1;
        var probes = 0;
        var delays = 0;
        var launches = 0;
        var operations = new RecoveryNativeOperations
        {
            ShellWindow = () => shell,
            PrimaryVisible = () =>
            {
                probes++;
                if (change == "always" || probes == 1)
                {
                    shell = change == "lost" ? 0 : shell + 1;
                }

                return true;
            },
            StartProcess = _ =>
            {
                launches++;
                shell = ReplacementHandle;
                return null;
            },
            Delay = _ => delays++,
        };
        var expected = change != "always";
        await Assert.That(WindowsRecoveryPlatform.EnsureExplorerAvailable(operations, true)).IsEqualTo(expected);
        await Assert.That(probes).IsEqualTo(expected ? StableProbe : RecoveryConstants.ExplorerPollCount + 1);
        await Assert.That(delays).IsEqualTo(expected ? 1 : RecoveryConstants.ExplorerPollCount);
        await Assert.That(launches).IsEqualTo(change == "lost" ? 1 : 0);
    }

    /// <summary>A genuinely missing process is launched once and the shell must appear within the bounded poll.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task MissingExplorerLaunchIsVerified()
    {
        const int AppearanceQuery = 3;
        var queries = 0;
        var launches = 0;
        var delays = 0;
        var operations = new RecoveryNativeOperations
        {
            ShellWindow = () =>
            {
                queries++;
                return queries >= AppearanceQuery ? 1 : 0;
            },
            ExplorerRunning = static () => false,
            StartProcess = _ =>
            {
                launches++;
                return null;
            },
            Delay = _ => delays++,
        };
        await Assert.That(WindowsRecoveryPlatform.EnsureExplorerAvailable(operations)).IsTrue();
        await Assert.That(launches).IsEqualTo(1);
        await Assert.That(delays).IsEqualTo(1);
    }

    /// <summary>Folder Explorer processes do not prevent restarting a missing desktop shell.</summary>
    /// <param name="appears">Whether the existing Explorer eventually publishes a shell window.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ExistingFolderExplorerDoesNotBlockShellRecovery(bool appears)
    {
        var queries = 0;
        var delays = 0;
        var launches = 0;
        var operations = new RecoveryNativeOperations
        {
            ShellWindow = () =>
            {
                queries++;
                return appears && queries > 1 ? 1 : 0;
            },
            ExplorerRunning = static () => true,
            StartProcess = _ =>
            {
                launches++;
                return null;
            },
            Delay = _ => delays++,
        };
        await Assert.That(WindowsRecoveryPlatform.EnsureExplorerAvailable(operations)).IsEqualTo(appears);
        await Assert.That(delays).IsEqualTo(appears ? 0 : RecoveryConstants.ExplorerPollCount);
        const int MaximumAttempts = 2;
        await Assert.That(launches).IsEqualTo(appears ? 1 : MaximumAttempts);
    }

    /// <summary>Native process and wait adapters work with an inert, test-owned child process and event.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task NativeWaitAndProcessBoundaries()
    {
        const int DeadlineMilliseconds = 2000;
        var operations = RecoveryNativeOperations.Default;
        using var current = Process.GetCurrentProcess();
        await Assert.That(operations.ProcessAlive(current)).IsTrue();
        await Assert.That(operations.WaitForExit(current, 0)).IsFalse();
        using var ready = new EventWaitHandle(true, EventResetMode.ManualReset);
        await Assert.That(operations.WaitForReady(ready)).IsTrue();
        await Assert.That(operations.Owner()).IsEqualTo(WindowsRecoveryJournalPlatform.CurrentOwner);
        _ = operations.ExplorerRunning();
        using var child = operations.StartProcess(RecoveryChild.Create())!;
        await using var input = child.StandardInput;
        await RecoveryChild.WaitUntilReady(child);
        await Assert.That(operations.WaitForExit(child, 0)).IsFalse();
        await input.WriteLineAsync("release");
        await Assert.That(operations.WaitForExit(child, DeadlineMilliseconds)).IsTrue();
        await Assert.That(operations.ProcessAlive(child)).IsFalse();
        using var unused = new WindowsRecoveryPlatform();
        await Assert.That(unused.IsGuardAlive).IsFalse();
        await Assert.That(WindowsRecoveryPlatform.EnsureExplorerAvailable()).IsTrue();
    }

    /// <summary>Verifies acknowledgement is withheld until the original primary role is visible.</summary>
    /// <param name="secondaryOnly">Whether no primary was visible before takeover.</param>
    /// <param name="appears">Whether a new primary becomes visible at the deadline.</param>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    [Arguments(false, true)]
    [Arguments(false, false)]
    [Arguments(true, false)]
    public async Task GuardWaitsForCapturedPrimary(bool secondaryOnly, bool appears)
    {
        const int LastCheck = RecoveryConstants.ExplorerPollCount + 1;
        using var scenario = new GuardScenario { SecondaryOnly = secondaryOnly };
        scenario.OnWait = scenario.ObserveCompletion;
        var queries = 0;
        var premature = false;
        scenario.PrimaryVisible = () =>
        {
            premature |= scenario.Journal.RequestReveal(0);
            return Interlocked.Increment(ref queries) == LastCheck && appears;
        };
        var result = RecoveryGuard.Run(Environment.ProcessId, 1, 0x8001, scenario.Token, scenario.Operations);
        await Assert.That(result).IsEqualTo(secondaryOnly || appears ? 0 : 1);
        await Assert.That(queries).IsEqualTo(secondaryOnly ? 0 : LastCheck);
        await Assert.That(premature).IsFalse();
        await Assert.That(scenario.Completion!.WaitOne(0)).IsEqualTo(secondaryOnly || appears);
        await Assert.That(scenario.Withdrawals).IsEqualTo(1);
        await Assert.That(scenario.Unregistrations).IsEqualTo(1);
    }

    /// <summary>Checks bounded discovery across hidden, impostor and visible Explorer taskbars.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task PrimaryDiscoveryFiltersCandidates()
    {
        const int Valid = 3;
        var queries = 0;
        var found = NativeMethods.HasVisiblePrimary(
            static (_, after, name, _) => name == "Shell_TrayWnd" ? after + 1 : 0,
            static handle => handle == Valid,
            static handle => handle != 1);
        await Assert.That(found).IsTrue();
        await Assert.That(NativeMethods.HasVisiblePrimary(static (_, _, _, _) => 0, static _ => true, static _ => true)).IsFalse();
        var loop = NativeMethods.HasVisiblePrimary((_, _, _, _) => Interlocked.Increment(ref queries), static _ => false, static _ => true);
        await Assert.That(loop).IsFalse();
        await Assert.That(queries).IsEqualTo(RecoveryConstants.MaximumTaskbars);
        var expected = false;
        foreach (var handle in NativeMethods.FindTaskbars())
        {
            expected |= !NativeMethods.IsSecondaryTaskbar(handle);
        }

        await Assert.That(RecoveryNativeOperations.Default.PrimaryVisible()).IsEqualTo(expected);
    }
}
