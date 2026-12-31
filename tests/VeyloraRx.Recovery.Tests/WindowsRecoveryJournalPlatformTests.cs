// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace VeyloraRx.Recovery.Tests;

/// <summary>Checks read-only process identity without changing the desktop.</summary>
public class WindowsRecoveryJournalPlatformTests
{
    /// <summary>Distinguishes process lifetime reuse and invalid windows without native mutation.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ExactProcessLifetime()
    {
        var platform = new WindowsRecoveryJournalPlatform();
        var owner = WindowsRecoveryJournalPlatform.CurrentOwner;
        await Assert.That(platform.SessionId).IsEqualTo(owner.SessionId);
        await Assert.That(platform.IsAlive(owner)).IsTrue();
        await Assert.That(platform.IsAlive(owner with { CreationTicks = 1 })).IsFalse();
        await Assert.That(platform.IsAlive(owner with { ProcessId = int.MaxValue })).IsFalse();
        await Assert.That(WindowsRecoveryJournalPlatform.JournalPath.EndsWith(".journal", StringComparison.Ordinal)).IsTrue();
        var window = new RecoveryWindowIdentity(0, owner, false);
        await Assert.That(platform.Matches(window)).IsFalse();
        await Assert.That(platform.SetVisible(window, false)).IsFalse();
    }

    /// <summary>Inaccessible identities are conservatively live while vanished and invalid process objects are dead.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task LookupFailureModes()
    {
        var owner = WindowsRecoveryJournalPlatform.CurrentOwner;
        var vanished = new WindowsRecoveryJournalPlatform(static _ => throw new InvalidOperationException(), static _ => true, static (_, _) => true);
        var denied = new WindowsRecoveryJournalPlatform(static _ => throw new System.ComponentModel.Win32Exception(), static _ => true, static (_, _) => true);
        await Assert.That(vanished.IsAlive(owner)).IsFalse();
        await Assert.That(denied.IsAlive(owner)).IsTrue();
        await Assert.That(static () => new WindowsRecoveryJournalPlatform(null!, static _ => true, static (_, _) => true)).Throws<ArgumentNullException>();
        await Assert.That(static () => new WindowsRecoveryJournalPlatform(System.Diagnostics.Process.GetProcessById, null!, static (_, _) => true)).Throws<ArgumentNullException>();
        await Assert.That(static () => new WindowsRecoveryJournalPlatform(System.Diagnostics.Process.GetProcessById, static _ => true, null!)).Throws<ArgumentNullException>();
    }
}
