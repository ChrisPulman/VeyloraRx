// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Recovery.Tests;

/// <summary>Checks guard replacement while independent repair callers still have handles.</summary>
public sealed class GuardGenerationTests
{
    /// <summary>Reusing either half of an older listener must not grant a new takeover.</summary>
    /// <param name="completion">Retain the completion event instead of the request.</param>
    /// <param name="signalled">Initial event state.</param>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task RetainedListener(bool completion, bool signalled)
    {
        using var scenario = new GuardScenario();
        var journal = scenario.Journal;
        var name = completion ? journal.CompletionName : journal.RequestName;
        using var stale = new EventWaitHandle(signalled, EventResetMode.ManualReset, name);
        var result = RecoveryGuard.Run(Environment.ProcessId, 1, 0x8001, scenario.Token, scenario.Operations);
        await Assert.That(result).IsEqualTo(1);
        await Assert.That(scenario.Ready).IsFalse();
        await Assert.That(scenario.Released).IsTrue();
        await Assert.That(scenario.Unregistrations).IsEqualTo(1);
        await Assert.That(scenario.Withdrawals).IsEqualTo(1);
        await Assert.That(scenario.Polls).IsEqualTo(0);
        await Assert.That(stale.WaitOne(0)).IsEqualTo(signalled);
        var partial = EventWaitHandle.TryOpenExisting(completion ? journal.RequestName : journal.CompletionName, out var other);
        using (other)
        {
            await Assert.That(partial).IsFalse();
        }
    }

    /// <summary>Exercises three real handshakes against the same journal while a repair client lingers.</summary>
    /// <param name="completion">Which event the first repair client keeps open.</param>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ListenerRollover(bool completion)
    {
        using var owner = new GuardScenario();
        using var blocked = new GuardScenario();
        using var replacement = new GuardScenario();
        var journal = owner.Journal;
        var premature = false;
        EventWaitHandle? held = null;
        owner.OnWait = () =>
        {
            held = EventWaitHandle.OpenExisting(completion ? journal.CompletionName : journal.RequestName);
            premature = journal.RequestReveal(0);
        };

        // Each attempt has a separate token and mapping, but uses the same owner's repair endpoint.
        int Run(GuardScenario attempt) => RecoveryGuard.Run(Environment.ProcessId, 1, 0x8001, attempt.Token, owner.Operations);
        try
        {
            await Assert.That(Run(owner)).IsEqualTo(0);
            await Assert.That(owner.Ready).IsTrue();
            await Assert.That(premature).IsFalse();
            await Assert.That(held!.WaitOne(0)).IsTrue();
            owner.OnWait = null;
            await Assert.That(Run(blocked)).IsEqualTo(1);
            await Assert.That(blocked.Ready).IsFalse();
            await Assert.That(blocked.Released).IsTrue();
            await Assert.That(held.WaitOne(0)).IsTrue();
        }
        finally
        {
            Interlocked.Exchange(ref held, null)?.Dispose();
        }

        owner.OnWait = () =>
        {
            owner.ObserveCompletion();
            premature = journal.RequestReveal(0);
        };
        await Assert.That(Run(replacement)).IsEqualTo(0);
        await Assert.That(replacement.Ready).IsTrue();
        await Assert.That(premature).IsFalse();
        await Assert.That(owner.Completion!.WaitOne(0)).IsTrue();
    }

    /// <summary>An incompatible request object must not strand a partial listener.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task ListenerCreationFailure()
    {
        using var scenario = new GuardScenario();
        using var collision = new Mutex(false, scenario.Journal.RequestName);
        var status = RecoveryGuard.Run(Environment.ProcessId, 1, 0x8001, scenario.Token, scenario.Operations);
        await Assert.That(status).IsEqualTo(1);
        await Assert.That(scenario.Ready).IsFalse();
        await Assert.That(scenario.Released).IsTrue();
        var found = EventWaitHandle.TryOpenExisting(scenario.Journal.CompletionName, out var unexpected);
        using (unexpected)
        {
            await Assert.That(found).IsFalse();
        }
    }
}
