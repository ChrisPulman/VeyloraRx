// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Diagnostics;

namespace VeyloraRx.Recovery.Tests;

/// <summary>Exercises full guard startup, ownership refusal and emergency recovery without any global shortcut.</summary>
public class GuardOrchestrationTests
{
    /// <summary>Names the exact simulated transaction owner.</summary>
    private static readonly RecoveryOwner Owner = new(1, 1, 0);

    /// <summary>Names the exact simulated Explorer taskbar.</summary>
    private static readonly RecoveryWindowIdentity Window = new(1, new(1, 1, 0), false);

    /// <summary>Refuses a replaced host before registration or immediately before readiness.</summary>
    /// <param name="check">The lifetime check to reject, or zero for a lost window.</param>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    public async Task LostHostDuringHandshake(int check)
    {
        using var scenario = new GuardScenario { RejectCheck = check, WindowSurvives = check != 0 };
        var status = RecoveryGuard.Run(Environment.ProcessId, 1, 0x8001, scenario.Token, scenario.Operations);
        await Assert.That(status).IsEqualTo(1);
        await Assert.That(scenario.Ready).IsFalse();
        await Assert.That(scenario.Polls).IsEqualTo(0);
        await Assert.That(scenario.Registrations).IsEqualTo(check == 1 ? 0 : 1);
        await Assert.That(scenario.Unregistrations).IsEqualTo(scenario.Registrations);
        await Assert.That(scenario.Released).IsEqualTo(check != 1);
    }

    /// <summary>Uses native parent signalling to restore a journal without a UI release message.</summary>
    /// <param name="lostJournal">Whether to rely on the independent guard copy after losing the fixture journal.</param>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task NativeParentExitReplaysIntent(bool lostJournal)
    {
        const int Deadline = 5000;
        using var child = Process.Start(RecoveryChild.Create())!;
        await using var input = child.StandardInput;
        await RecoveryChild.WaitUntilReady(child);
        var owner = new RecoveryOwner(child.Id, child.StartTime.ToUniversalTime().Ticks, child.SessionId);
        using var scenario = new GuardScenario { ExitPoll = int.MaxValue, RealOwner = owner };
        scenario.Platform.SessionId = owner.SessionId;
        using var snapshot = scenario.OpenSnapshot(owner);
        var running = Task.Run(() => RecoveryGuard.Run(owner.ProcessId, 1, 0x8001, scenario.Token, scenario.Operations));
        try
        {
            await Assert.That(SpinWait.SpinUntil(() => scenario.Ready, Deadline)).IsTrue();
            await Assert.That(snapshot.Accept(scenario.Operations.Native)).IsTrue();
            await Assert.That(scenario.Journal.Prepare(owner, snapshot.Windows, snapshot)).IsTrue();
            await Assert.That(scenario.Journal.Hide(owner, snapshot.Windows[0], scenario.Platform)).IsTrue();
            await Assert.That(snapshot.Pending).IsTrue();
            if (lostJournal)
            {
                File.Delete(scenario.Path);
            }

            await Assert.That(scenario.Platform.Calls).IsEqualTo("H");
            await Assert.That(scenario.Released).IsFalse();
        }
        finally
        {
            await input.WriteLineAsync("release");
            await running.WaitAsync(TimeSpan.FromMilliseconds(Deadline));
        }

        await Assert.That(await running).IsEqualTo(0);
        await Assert.That(child.HasExited).IsTrue();
        await Assert.That(snapshot.Pending).IsFalse();
        await Assert.That(scenario.Released).IsTrue();
        await Assert.That(scenario.Platform.Calls).IsEqualTo("HR");
        await Assert.That(scenario.Notifications).IsEqualTo(0);
        await Assert.That(scenario.Unregistrations).IsEqualTo(1);
        await Assert.That(File.Exists(scenario.Path)).IsFalse();
    }

    /// <summary>Requests emergency restoration while the simulated UI owner remains alive and silent.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task IndependentRelease()
    {
        const int Deadline = 5000;
        using var scenario = new GuardScenario { ExitPoll = int.MaxValue };
        scenario.Platform.OwnerAlive = true;
        await Assert.That(scenario.Journal.Prepare(Owner, [Window])).IsTrue();
        var running = Task.Run(() => RecoveryGuard.Run(Environment.ProcessId, 1, 0x8001, scenario.Token, scenario.Operations));
        await Assert.That(SpinWait.SpinUntil(() => scenario.Ready, Deadline)).IsTrue();
        using var repair = new WindowsRecoveryPlatform(new(scenario.Path), scenario.Platform, scenario.Operations.Native);
        await Assert.That(repair.RestoreExplorer()).IsTrue();
        await Assert.That(await running.WaitAsync(TimeSpan.FromMilliseconds(Deadline))).IsEqualTo(0);
        await Assert.That(scenario.Notifications).IsEqualTo(1);
        await Assert.That(scenario.Platform.Calls).IsEqualTo("R");
        await Assert.That(scenario.Released).IsTrue();
        await Assert.That(File.Exists(scenario.Path)).IsFalse();
    }

    /// <summary>Rejects partial listeners and timeouts without changing another live owner's transaction.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task IncompleteListener()
    {
        using var scenario = new GuardScenario();
        using var request = new EventWaitHandle(false, EventResetMode.ManualReset, scenario.Journal.RequestName);
        using var repair = new WindowsRecoveryPlatform(scenario.Journal, scenario.Platform, scenario.Operations.Native);
        await Assert.That(repair.RestoreExplorer()).IsFalse();
        await Assert.That(request.WaitOne(0)).IsTrue();
        _ = request.Reset();
        using var completed = new EventWaitHandle(false, EventResetMode.ManualReset, scenario.Journal.CompletionName);
        await Assert.That(scenario.Journal.RequestReveal(0)).IsFalse();
        await Assert.That(request.WaitOne(0)).IsTrue();
        await Assert.That(scenario.Platform.Calls).IsEmpty();
    }

    /// <summary>Retries a failed visibility postcondition before leaving the guard.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task RetriesTransientVisibilityFailure()
    {
        using var scenario = new GuardScenario();
        await Assert.That(scenario.Journal.Prepare(Owner, [Window])).IsTrue();
        scenario.Platform.OnSet = _ => scenario.Platform.Success = scenario.Platform.Calls.Length > 0;
        await Assert.That(RecoveryGuard.Run(Environment.ProcessId, 1, 0x8001, scenario.Token, scenario.Operations)).IsEqualTo(0);
        await Assert.That(scenario.Platform.Calls).IsEqualTo("RR");
        await Assert.That(File.Exists(scenario.Path)).IsFalse();
    }

    /// <summary>Preserves a damaged journal and reports an unavailable shell without changing its windows.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task ColdRestoreIsConservative()
    {
        using var scenario = new GuardScenario { ExplorerAvailable = false };
        using var repair = new WindowsRecoveryPlatform(scenario.Journal, scenario.Platform, scenario.Operations.Native);
        await Assert.That(repair.RestoreExplorer()).IsFalse();
        scenario.ExplorerAvailable = true;
        await File.WriteAllBytesAsync(scenario.Path, [0, 0, 0, 0]);
        await Assert.That(repair.RestoreExplorer()).IsFalse();
        await Assert.That(File.Exists(scenario.Path)).IsTrue();
        await Assert.That(scenario.Platform.Calls).IsEmpty();
    }

    /// <summary>Parent death and independent emergency input restore the durable transaction.</summary>
    /// <param name="emergency">Whether recovery is caused by emergency input.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task FullGuardRecovery(bool emergency)
    {
        using var scenario = new GuardScenario { Emergency = emergency, ExitPoll = emergency ? int.MaxValue : 1 };
        await Assert.That(scenario.Journal.Prepare(Owner, [Window])).IsTrue();
        var status = RecoveryGuard.Run(Environment.ProcessId, 1, 0x8001, scenario.Token, scenario.Operations);
        await Assert.That(status).IsEqualTo(0);
        await Assert.That(scenario.Ready).IsTrue();
        await Assert.That(scenario.Released).IsTrue();
        await Assert.That(scenario.Notifications).IsEqualTo(emergency ? 1 : 0);
        await Assert.That(scenario.Unregistrations).IsEqualTo(1);
        await Assert.That(scenario.Withdrawals).IsEqualTo(1);
        await Assert.That(File.Exists(scenario.Path)).IsFalse();
    }

    /// <summary>Failed identity, process, executable and hotkey prerequisites never acknowledge readiness.</summary>
    /// <param name="mode">The failed prerequisite.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(4)]
    public async Task GuardPrerequisiteFailure(int mode)
    {
        const int WrongExecutable = 2;
        const int HotkeyConflict = 3;
        const int SnapshotTooLarge = 4;
        const int Failure = 1;
        const int InvalidUsage = 2;
        using var scenario = new GuardScenario
        {
            ValidOwner = mode != 0,
            InvalidHandle = mode == 1,
            SameExecutable = mode != WrongExecutable,
            HotkeyAvailable = mode != HotkeyConflict,
            Count = mode == SnapshotTooLarge ? RecoveryConstants.MaximumTaskbars + 1 : 1,
        };
        var status = RecoveryGuard.Run(Environment.ProcessId, 1, 0x8001, scenario.Token, scenario.Operations);
        await Assert.That(status).IsEqualTo(mode == 0 ? InvalidUsage : Failure);
        await Assert.That(scenario.Ready).IsFalse();
    }

    /// <summary>Lost handshake objects cannot strand acquired hotkeys or a durable transaction.</summary>
    /// <param name="mode">The handshake object removed before discovery.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    public async Task InterruptedHandshakeRestoresAndUnregisters(int mode)
    {
        using var scenario = new GuardScenario();
        await Assert.That(scenario.Journal.Prepare(Owner, [Window])).IsTrue();
        scenario.RemoveHandshake(mode);
        await Assert.That(RecoveryGuard.Run(Environment.ProcessId, 1, 0x8001, scenario.Token, scenario.Operations)).IsEqualTo(1);
        await Assert.That(scenario.Unregistrations).IsEqualTo(1);
        await Assert.That(scenario.Withdrawals).IsEqualTo(1);
        await Assert.That(File.Exists(scenario.Path)).IsFalse();
    }

    /// <summary>Native discovery and storage failures unwind recovery ownership before readiness.</summary>
    /// <param name="unauthorized">Whether discovery fails because access was denied.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DiscoveryFailureRestoresAndUnregisters(bool unauthorized)
    {
        using var scenario = new GuardScenario { DiscoveryFailure = unauthorized ? new UnauthorizedAccessException() : new System.ComponentModel.Win32Exception() };
        await Assert.That(scenario.Journal.Prepare(Owner, [Window])).IsTrue();
        await Assert.That(RecoveryGuard.Run(Environment.ProcessId, 1, 0x8001, scenario.Token, scenario.Operations)).IsEqualTo(1);
        await Assert.That(scenario.Unregistrations).IsEqualTo(1);
        await Assert.That(scenario.Withdrawals).IsEqualTo(1);
        await Assert.That(scenario.Ready).IsFalse();
        await Assert.That(File.Exists(scenario.Path)).IsFalse();
    }

    /// <summary>Failed restoration stays durable and is reflected in the guard exit status.</summary>
    /// <param name="mode">The postcondition or storage failure.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(4)]
    public async Task GuardRecoveryFailure(int mode)
    {
        const int Corrupt = 1;
        const int Io = 2;
        const int Access = 3;
        const int Explorer = 4;
        using var scenario = new GuardScenario();
        await Assert.That(scenario.Journal.Prepare(Owner, [Window])).IsTrue();
        scenario.Platform.Success = mode != 0;
        scenario.ExplorerAvailable = mode != Explorer;
        if (mode == Corrupt)
        {
            File.WriteAllBytes(scenario.Path, [0, 0, 0, 0]);
        }

        scenario.Platform.OnSet = _ =>
        {
            if (mode == Io)
            {
                throw new IOException();
            }

            if (mode == Access)
            {
                throw new UnauthorizedAccessException();
            }
        };
        await Assert.That(RecoveryGuard.Run(Environment.ProcessId, 1, 0x8001, scenario.Token, scenario.Operations)).IsEqualTo(1);
        await Assert.That(scenario.Unregistrations).IsEqualTo(1);
        await Assert.That(scenario.Released).IsTrue();
    }

    /// <summary>Ensures unexpected discovery faults escape after independent cleanup.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task UnexpectedDiscoveryFailurePreservesCleanup()
    {
        using var scenario = new GuardScenario { DiscoveryFailure = new InvalidOperationException() };
        await Assert.That(() => RecoveryGuard.Run(Environment.ProcessId, 1, 0x8001, scenario.Token, scenario.Operations)).Throws<InvalidOperationException>();
        await Assert.That(scenario.Ready).IsFalse();
        await Assert.That(scenario.Withdrawals).IsEqualTo(1);
        await Assert.That(scenario.Unregistrations).IsEqualTo(1);
    }
}
