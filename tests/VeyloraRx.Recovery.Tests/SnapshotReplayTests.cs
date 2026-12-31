// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Recovery.Tests;

/// <summary>Exercises the independent recovery snapshot after normal replay fails.</summary>
public sealed class SnapshotReplayTests
{
    /// <summary>Verifies the host attempts to reveal the captured taskbar without discarding the journal.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task HostFallbackRetainsJournal()
    {
        using var scenario = new RecoveryScenario();
        await Assert.That(scenario.Platform.ArmGuard(1, 0x8001)).IsTrue();
        await Assert.That(scenario.Platform.TakeOver()).IsTrue();
        scenario.JournalPlatform.Success = false;
        scenario.Platform.Reveal(1);
        await Assert.That(scenario.Fallbacks).IsEqualTo(1);
        await Assert.That(File.Exists(scenario.Path)).IsTrue();
        scenario.JournalPlatform.Success = true;
        scenario.Platform.Reveal(1);
        await Assert.That(File.Exists(scenario.Path)).IsFalse();
    }

    /// <summary>Retries only verified taskbars from the same session and refuses a different transaction.</summary>
    /// <param name="match">Whether the captured HWND still matches.</param>
    /// <param name="otherOwner">Whether a different process owns the journal.</param>
    /// <param name="expectedFallbacks">Expected in-memory recovery attempts.</param>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    [Arguments(true, false, 1)]
    [Arguments(false, false, 0)]
    [Arguments(true, true, 0)]
    public async Task GuardRetainsFailedReplay(bool match, bool otherOwner, int expectedFallbacks)
    {
        using var scenario = new GuardScenario();
        const int OtherStart = 2;
        var owner = new RecoveryOwner(1, otherOwner ? OtherStart : 1, 0);
        scenario.Platform.Success = false;
        scenario.Platform.OwnerAlive = true;
        scenario.Platform.Match = match;
        await Assert.That(scenario.Journal.Prepare(owner, [new(1, owner, false)])).IsTrue();
        using var acknowledged = new EventWaitHandle(false, EventResetMode.ManualReset, scenario.Journal.CompletionName);
        var status = RecoveryGuard.Run(Environment.ProcessId, 1, 0x8001, scenario.Token, scenario.Operations);
        await Assert.That(status).IsEqualTo(1);
        await Assert.That(acknowledged.WaitOne(0)).IsFalse();
        await Assert.That(scenario.Fallbacks).IsEqualTo(expectedFallbacks);
        await Assert.That(File.Exists(scenario.Path)).IsTrue();
        await Assert.That(scenario.Unregistrations).IsEqualTo(1);
    }

    /// <summary>Distinguishes transient native lookup errors from an unrelated application failure.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task SnapshotAcquisitionFailures()
    {
        Exception fault = new InvalidOperationException();
        var operations = new RecoveryNativeOperations { Capture = _ => throw fault };
        await Assert.That(operations.CaptureSnapshot([1])).IsEmpty();
        fault = new System.ComponentModel.Win32Exception();
        await Assert.That(operations.CaptureSnapshot([1])).IsEmpty();
        fault = new NotSupportedException();
        await Assert.That(() => operations.CaptureSnapshot([1])).Throws<NotSupportedException>();
    }

    /// <summary>Prevents takeover after a capture race or a session mismatch.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task DisappearingWindowAbortsReadiness()
    {
        using var scenario = new GuardScenario { LostHandle = true };
        var status = RecoveryGuard.Run(Environment.ProcessId, 1, 0x8001, scenario.Token, scenario.Operations);
        await Assert.That(status).IsEqualTo(1);
        await Assert.That(scenario.Ready).IsFalse();
        await Assert.That(scenario.Released).IsTrue();
        scenario.Operations.Native.RestoreSnapshot(scenario.Platform, [new(1, new(1, 1, 1), false)]);
        await Assert.That(scenario.Fallbacks).IsEqualTo(0);
    }
}
