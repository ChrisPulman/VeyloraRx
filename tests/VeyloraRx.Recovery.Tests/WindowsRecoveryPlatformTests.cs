// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace VeyloraRx.Recovery.Tests;

/// <summary>Checks native availability and isolated journal boundaries without acquiring desktop ownership.</summary>
public class WindowsRecoveryPlatformTests
{
    /// <summary>Unarmed paths cannot hide Explorer and stale replay uses only the injected fake surfaces.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task UnarmedAndIsolatedRecovery()
    {
        await Assert.That(NativeMethods.GetShellWindow() != 0).IsTrue();
        var path = Path.Combine(Path.GetTempPath(), $"VeyloraRx.Recovery.Platform.{Guid.NewGuid():N}.journal");
        var journal = new RecoveryJournal(path);
        var fake = new FakeJournalPlatform();
        try
        {
            using var platform = new WindowsRecoveryPlatform(journal, fake);
            await Assert.That(platform.IsGuardAlive).IsFalse();
            await Assert.That(platform.TakeOver()).IsFalse();
            await Assert.That(platform.EnsureExplorer()).IsTrue();
            await Assert.That(platform.RestoreExplorer()).IsTrue();
            await Assert.That(journal.Prepare(new(1, 1, 0), [new(1, new(1, 1, 0), false)])).IsTrue();
            fake.OwnerAlive = true;
            await Assert.That(platform.RestoreExplorer()).IsFalse();
            fake.OwnerAlive = false;
            await Assert.That(platform.RestoreExplorer()).IsTrue();
            await Assert.That(fake.Calls).IsEqualTo("R");
            platform.Reveal(0);
            await Assert.That(platform.IsGuardAlive).IsFalse();
            await Assert.That(() => new WindowsRecoveryPlatform(null!, fake)).Throws<ArgumentNullException>();
            await Assert.That(() => new WindowsRecoveryPlatform(journal, null!)).Throws<ArgumentNullException>();
        }
        finally
        {
            File.Delete(path);
            File.Delete($"{path}.pending");
        }
    }
}
