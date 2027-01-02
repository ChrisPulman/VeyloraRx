// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace VeyloraRx.Recovery.Tests;

/// <summary>Verifies independent repair acknowledgements across guard generations.</summary>
public sealed class GuardOutcomeTests
{
    /// <summary>Keeps the real guard signals open through completion and checks prompt delivery.</summary>
    /// <param name="withdrawn">Whether the simulated desktop can hide its bars.</param>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task GuardReportsOutcome(bool withdrawn)
    {
        using var scenario = new GuardScenario { VisiblePolls = withdrawn ? 0 : int.MaxValue };
        var journal = scenario.Journal;
        EventWaitHandle? request = null;
        EventWaitHandle? incomplete = null;
        scenario.OnWait = () =>
        {
            scenario.ObserveCompletion();
            request = EventWaitHandle.OpenExisting(journal.RequestName);
            incomplete = EventWaitHandle.OpenExisting(journal.IncompleteName);
        };
        try
        {
            var exit = RecoveryGuard.Run(Environment.ProcessId, 1, 0x8001, scenario.Token, scenario.Operations);
            await Assert.That(exit).IsEqualTo(withdrawn ? 0 : 1);
            await Assert.That(scenario.Completion!.WaitOne(0)).IsEqualTo(withdrawn);
            await Assert.That(incomplete!.WaitOne(0)).IsEqualTo(!withdrawn);
            var start = Stopwatch.GetTimestamp();
            var result = journal.RequestReveal(RecoveryConstants.RepairTimeoutMilliseconds);
            var elapsed = Stopwatch.GetElapsedTime(start);
            await Assert.That(request!.WaitOne(0)).IsTrue();
            await Assert.That(result).IsEqualTo(withdrawn);
            await Assert.That(elapsed).IsLessThan(TimeSpan.FromSeconds(1));
        }
        finally
        {
            Interlocked.Exchange(ref request, null)?.Dispose();
            Interlocked.Exchange(ref incomplete, null)?.Dispose();
        }
    }

    /// <summary>Rejects reuse of a prior negative acknowledgement and releases partial signals.</summary>
    /// <param name="signalled">The state of the prior event.</param>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task RetainedFailureBlocksReplacement(bool signalled)
    {
        using var scenario = new GuardScenario();
        var journal = scenario.Journal;
        using var held = new EventWaitHandle(signalled, EventResetMode.ManualReset, journal.IncompleteName);
        var result = RecoveryGuard.Run(Environment.ProcessId, 1, 0x8001, scenario.Token, scenario.Operations);
        await Assert.That(result).IsEqualTo(1);
        await Assert.That(scenario.Ready).IsFalse();
        await Assert.That(held.WaitOne(0)).IsEqualTo(signalled);
        await Assert.That(() => EventWaitHandle.OpenExisting(journal.CompletionName)).Throws<WaitHandleCannotBeOpenedException>();
        await Assert.That(() => EventWaitHandle.OpenExisting(journal.RequestName)).Throws<WaitHandleCannotBeOpenedException>();
    }

    /// <summary>Supports earlier guards while giving explicit failure precedence over success.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task LegacyAndConflictingSignals()
    {
        using var scenario = new GuardScenario();
        var journal = scenario.Journal;
        using var request = new EventWaitHandle(false, EventResetMode.ManualReset, journal.RequestName);
        using var completed = new EventWaitHandle(true, EventResetMode.ManualReset, journal.CompletionName);
        await Assert.That(journal.RequestReveal(0)).IsTrue();
        using var incomplete = new EventWaitHandle(true, EventResetMode.ManualReset, journal.IncompleteName);
        await Assert.That(journal.RequestReveal(0)).IsFalse();
    }
}
