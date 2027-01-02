// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Recovery.Tests;

/// <summary>Exercises orphaned recovery while the Windows primary taskbar is being replaced.</summary>
public sealed class ColdPrimaryTests
{
    /// <summary>Names the exact simulated transaction owner.</summary>
    private static readonly RecoveryOwner Owner = new(1, 1, 0);

    /// <summary>Names the exact simulated Explorer taskbar.</summary>
    private static readonly RecoveryWindowIdentity Window = new(1, new(1, 1, 0), false);

    /// <summary>Checks a shell that exits while the retired primary is being replaced.</summary>
    /// <param name="guard">Run the independent guard or cold repair.</param>
    /// <param name="returns">Whether the fake launcher supplies a replacement shell.</param>
    /// <returns>Recovery assertions.</returns>
    [Test]
    [Arguments(true, true)]
    [Arguments(true, false)]
    [Arguments(false, true)]
    [Arguments(false, false)]
    public async Task LateShellLoss(bool guard, bool returns)
    {
        using var scenario = new GuardScenario();
        scenario.OnWait = scenario.ObserveCompletion;
        using var repair = new WindowsRecoveryPlatform(scenario.Journal, scenario.Platform, scenario.Operations.Native);
        await Assert.That(scenario.Journal.Prepare(Owner, [Window])).IsTrue();
        scenario.Platform.ReplacedHandle = Window.Handle;
        var launches = 0;
        scenario.PrimaryVisible = () => scenario.ExplorerAvailable = launches > 0;
        scenario.LaunchExplorer = () =>
        {
            launches++;
            scenario.ExplorerAvailable = returns;
        };
        var success = guard ? RecoveryGuard.Run(Environment.ProcessId, 1, 0x8001, scenario.Token, scenario.Operations) == 0 : repair.RestoreExplorer();
        await Assert.That(success).IsEqualTo(returns);
        const int MaximumAttempts = 2;
        await Assert.That(launches).IsEqualTo(returns ? 1 : MaximumAttempts);
        await Assert.That(scenario.Delays).IsEqualTo(returns ? 1 : RecoveryConstants.ExplorerPollCount);
        await Assert.That(scenario.Completion?.WaitOne(0)).IsEqualTo(guard ? returns : (bool?)null);
        await Assert.That(File.Exists(scenario.Path)).IsEqualTo(!returns);
        await Assert.That(scenario.Platform.Calls).IsEmpty();
    }

    /// <summary>Preserves orphaned intent until a later repair confirms a real primary.</summary>
    /// <returns>Journal and process assertions.</returns>
    [Test]
    public async Task UnreadableLaunchPreservesIntent()
    {
        using var scenario = new GuardScenario();
        scenario.Platform.ReplacedHandle = Window.Handle;
        await Assert.That(scenario.Journal.Prepare(Owner, [Window])).IsTrue();
        var launches = 0;
        var polls = 0;
        var ready = false;
        var native = new RecoveryNativeOperations
        {
            ShellWindow = () => ready ? 1 : 0,
            PrimaryVisible = () => ready,
            StartProcess = _ =>
            {
                launches++;
                return System.Diagnostics.Process.GetCurrentProcess();
            },
            WaitForExit = static (_, _) => throw new UnauthorizedAccessException(),
            Delay = _ => polls++,
        };

        var outcome = scenario.Journal.RecoverShell(scenario.Platform, native);
        await Assert.That(outcome).IsEqualTo(ReplayResult.AwaitingPrimary);
        await Assert.That(File.Exists(scenario.Path)).IsTrue();
        ready = true;
        await Assert.That(scenario.Journal.RecoverShell(scenario.Platform, native)).IsEqualTo(ReplayResult.Complete);
        await Assert.That(File.Exists(scenario.Path)).IsFalse();
        await Assert.That(polls).IsEqualTo(RecoveryConstants.ExplorerPollCount);
        await Assert.That(launches).IsEqualTo(1);
        await Assert.That(scenario.Platform.Calls).IsEmpty();
    }

    /// <summary>The final poll can still repair a missing shell without adding any more waits.</summary>
    /// <param name="denied">Whether Windows refuses to launch Explorer.</param>
    /// <returns>Recovery and journal assertions.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ShellLostOnFinalPoll(bool denied)
    {
        using var scenario = new GuardScenario();
        scenario.Platform.ReplacedHandle = Window.Handle;
        await Assert.That(scenario.Journal.Prepare(Owner, [Window])).IsTrue();
        var attempted = false;
        scenario.PrimaryVisible = () =>
        {
            if (scenario.Delays == RecoveryConstants.ExplorerPollCount - 1)
            {
                scenario.ExplorerAvailable = false;
            }

            return attempted;
        };
        scenario.LaunchExplorer = () =>
        {
            attempted = true;
            if (denied)
            {
                throw new UnauthorizedAccessException();
            }

            scenario.ExplorerAvailable = true;
        };
        var result = scenario.Journal.RecoverShell(scenario.Platform, scenario.Operations.Native);
        await Assert.That(result).IsEqualTo(denied ? ReplayResult.AwaitingPrimary : ReplayResult.Complete);
        await Assert.That(attempted).IsTrue();
        await Assert.That(scenario.Delays).IsEqualTo(RecoveryConstants.ExplorerPollCount);
        await Assert.That(File.Exists(scenario.Path)).IsEqualTo(denied);
    }

    /// <summary>Repeated shell failures never reset the poll budget or cause an unlimited launch loop.</summary>
    /// <param name="stable">Whether the second shell survives.</param>
    /// <returns>Launch and deadline assertions.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ReplacementCrashesDuringStartup(bool stable)
    {
        const int Attempts = 2;
        using var scenario = new GuardScenario { ExplorerAvailable = false };
        var launches = 0;
        scenario.LaunchExplorer = () =>
        {
            launches++;
            scenario.ExplorerAvailable = true;
        };
        scenario.PrimaryVisible = () => scenario.ExplorerAvailable = stable && launches == Attempts;
        await Assert.That(WindowsRecoveryPlatform.EnsureExplorerAvailable(scenario.Operations.Native, true)).IsEqualTo(stable);
        await Assert.That(launches).IsEqualTo(Attempts);
        await Assert.That(scenario.Delays).IsEqualTo(stable ? 1 : RecoveryConstants.ExplorerPollCount);
    }

    /// <summary>Restores a surviving secondary immediately but waits for a verified replacement primary.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task TimeoutPreservesIntentForRetry()
    {
        const int LastPoll = RecoveryConstants.ExplorerPollCount + 1;
        using var scenario = new GuardScenario();
        using var repair = new WindowsRecoveryPlatform(scenario.Journal, scenario.Platform, scenario.Operations.Native);
        var secondary = Window with { Handle = Window.Handle + 1, Secondary = true };
        await Assert.That(scenario.Journal.Prepare(Owner, [Window, secondary])).IsTrue();
        scenario.Platform.ReplacedHandle = Window.Handle;
        var checks = 0;
        scenario.PrimaryVisible = () => Interlocked.Increment(ref checks) > LastPoll;
        await Assert.That(repair.RestoreExplorer()).IsFalse();
        await Assert.That(checks).IsEqualTo(LastPoll);
        await Assert.That(File.Exists(scenario.Path)).IsTrue();
        await Assert.That(scenario.Platform.Calls).IsEqualTo("R");
        await Assert.That(repair.RestoreExplorer()).IsTrue();
        await Assert.That(scenario.Platform.Calls).IsEqualTo("RR");
        await Assert.That(File.Exists(scenario.Path)).IsFalse();
    }

    /// <summary>Blocks takeover before launching a guard while the previous shell remains unresolved.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task NoGuardBeforePrimary()
    {
        using var scenario = new GuardScenario { PrimaryVisible = static () => false };
        using var repair = new WindowsRecoveryPlatform(scenario.Journal, scenario.Platform, scenario.Operations.Native);
        scenario.Platform.Match = false;
        await Assert.That(scenario.Journal.Prepare(Owner, [Window])).IsTrue();
        await Assert.That(repair.ArmGuard(1, 0x8001)).IsFalse();
        await Assert.That(File.Exists(scenario.Path)).IsTrue();
        await Assert.That(scenario.Platform.Calls).IsEmpty();
    }

    /// <summary>Rejects a lost shell or a changed authority after polling outside the journal mutex.</summary>
    /// <param name="change">Which prerequisite is lost before commit.</param>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    [Arguments("session")]
    [Arguments("owner")]
    [Arguments("shell")]
    [Arguments("primary")]
    public async Task RecheckBeforeCommit(string change)
    {
        using var scenario = new GuardScenario();
        using var repair = new WindowsRecoveryPlatform(scenario.Journal, scenario.Platform, scenario.Operations.Native);
        scenario.Platform.Match = false;
        await Assert.That(scenario.Journal.Prepare(Owner, [Window])).IsTrue();
        var probes = 0;
        scenario.PrimaryVisible = () =>
        {
            scenario.Platform.SessionId = change == "session" ? 1 : 0;
            scenario.Platform.OwnerAlive = change == "owner";
            scenario.ExplorerAvailable = change != "shell";
            return Interlocked.Increment(ref probes) == 1 || change != "primary";
        };
        await Assert.That(repair.RestoreExplorer()).IsFalse();
        await Assert.That(File.Exists(scenario.Path)).IsTrue();
        await Assert.That(scenario.Platform.Calls).IsEmpty();
    }

    /// <summary>Keeps the journal when the shell disappears during the final primary check.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task ShellDisappearsDuringCommitProbe()
    {
        const int CommitProbe = 2;
        using var scenario = new GuardScenario();
        using var repair = new WindowsRecoveryPlatform(scenario.Journal, scenario.Platform, scenario.Operations.Native);
        scenario.Platform.Match = false;
        await Assert.That(scenario.Journal.Prepare(Owner, [Window])).IsTrue();
        var probes = 0;
        scenario.PrimaryVisible = () =>
        {
            if (Interlocked.Increment(ref probes) == CommitProbe)
            {
                scenario.ExplorerAvailable = false;
            }

            return true;
        };
        await Assert.That(repair.RestoreExplorer()).IsFalse();
        await Assert.That(probes).IsEqualTo(CommitProbe);
        await Assert.That(File.Exists(scenario.Path)).IsTrue();
        scenario.ExplorerAvailable = true;
        await Assert.That(repair.RestoreExplorer()).IsTrue();
        await Assert.That(File.Exists(scenario.Path)).IsFalse();
        await Assert.That(scenario.Platform.Calls).IsEmpty();
    }

    /// <summary>Allows another repair to finish during discovery without consuming a new transaction.</summary>
    /// <param name="replacement">A new owner, changed taskbar identities or a completed transaction.</param>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    [Arguments("completed")]
    [Arguments("owner")]
    [Arguments("windows")]
    public async Task ConcurrentRecovery(string replacement)
    {
        const string Completed = "completed";
        using var scenario = new GuardScenario();
        using var repair = new WindowsRecoveryPlatform(scenario.Journal, scenario.Platform, scenario.Operations.Native);
        scenario.Platform.Match = false;
        await Assert.That(scenario.Journal.Prepare(Owner, [Window])).IsTrue();
        const int Deadline = 5000;
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var resume = new ManualResetEventSlim();
        scenario.PrimaryVisible = () =>
        {
            scenario.PrimaryVisible = static () => true;
            started.SetResult();
            return resume.Wait(Deadline);
        };
        var pending = Task.Run(repair.RestoreExplorer);
        await started.Task.WaitAsync(TimeSpan.FromMilliseconds(Deadline));
        var peer = new RecoveryJournal(scenario.Path);
        var replayed = peer.RecoverShell(scenario.Platform, scenario.Operations.Native) == ReplayResult.Complete;
        var next = replacement == "owner" ? Owner with { CreationTicks = Owner.CreationTicks + 1 } : Owner;
        var prepared = replacement == Completed || peer.Prepare(next, [Window with { Handle = Window.Handle + 1 }]);
        resume.Set();
        await Assert.That(await pending).IsEqualTo(replacement == Completed);
        await Assert.That(replayed).IsTrue();
        await Assert.That(prepared).IsTrue();
        await Assert.That(File.Exists(scenario.Path)).IsEqualTo(replacement != Completed);
        await Assert.That(scenario.Platform.Calls).IsEmpty();
    }
}
