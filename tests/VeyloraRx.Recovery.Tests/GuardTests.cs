// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using VeyloraRx.Recovery;

namespace VeyloraRx.Recovery.Tests;

/// <summary>Exercises recovery validation and the real wait loop without changing the desktop.</summary>
public sealed class GuardTests
{
    /// <summary>Rejects invalid identity, handle and message arguments before registering a hotkey.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task RejectsInvalidHosts()
    {
        const int InvalidUsage = 2;
        const int Message = 0x8001;
        const int BeyondRange = 0xC000;
        var token = System.Security.Cryptography.RandomNumberGenerator.GetHexString(RecoveryConstants.TokenBytes + RecoveryConstants.TokenBytes);
        var pid = Environment.ProcessId;
        await Assert.That(RecoveryGuard.Run(pid, 0, Message, token[1..])).IsEqualTo(InvalidUsage);
        await Assert.That(RecoveryGuard.Run(0, 0, Message, token)).IsEqualTo(InvalidUsage);
        await Assert.That(RecoveryGuard.Run(pid, 0, 1, token)).IsEqualTo(InvalidUsage);
        await Assert.That(RecoveryGuard.Run(pid, 0, BeyondRange, token)).IsEqualTo(InvalidUsage);
        await Assert.That(RecoveryGuard.Run(pid, 0, Message, token)).IsEqualTo(InvalidUsage);
    }

    /// <summary>Bounds the watchdog even when the host process survives a lost window.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task Watchdog()
    {
        const int InvalidWindow = -42;
        const int Notification = 0x8002;
        const int WatchdogSeconds = 12;
        using var release = new EventWaitHandle(true, EventResetMode.ManualReset);
        using var parent = Process.GetCurrentProcess();
        using var handle = NativeMethods.OpenProcess(RecoveryConstants.SynchronizeAccess, false, (uint)parent.Id);
        await Assert.That(handle.IsInvalid).IsFalse();
        RecoveryGuard.Observe(handle, release, InvalidWindow, Notification);
        _ = release.Reset();
        await Assert.That(NativeMethods.GetWindowThreadProcessId(InvalidWindow, out _)).IsEqualTo(0U);
        var timeout = TimeSpan.FromSeconds(WatchdogSeconds);
        await Task.Run(() => RecoveryGuard.Observe(handle, release, InvalidWindow, Notification)).WaitAsync(timeout);
        await Assert.That(release.WaitOne(0)).IsFalse();
    }

    /// <summary>Inspects Explorer identities read-only and rejects a null handle before visibility calls.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task VerifiesWindowIdentity()
    {
        await Assert.That(NativeMethods.IsExplorerTaskbar(0)).IsFalse();
        await Assert.That(NativeMethods.SetTaskbarVisibility(0, false)).IsFalse();
        await Assert.That(NativeMethods.RestoreTaskbars([0])).IsTrue();
        foreach (var window in NativeMethods.FindTaskbars(false))
        {
            await Assert.That(NativeMethods.IsExplorerTaskbar(window)).IsTrue();
        }

        var snapshot = NativeMethods.FindTaskbars();
        foreach (var taskbar in snapshot)
        {
            await Assert.That(NativeMethods.IsWindowVisible(taskbar)).IsTrue();
        }
    }
}
