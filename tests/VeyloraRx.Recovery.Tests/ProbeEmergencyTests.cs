// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace VeyloraRx.Recovery.Tests;

/// <summary>Verifies a request that arrives while the guard checks host responsiveness.</summary>
public sealed class ProbeEmergencyTests
{
    /// <summary>Private queue signal.</summary>
    private const string Hotkey = "hotkey";

    /// <summary>Independent recovery request.</summary>
    private const string Request = "request";

    /// <summary>Normal guard release.</summary>
    private const string Release = "release";

    /// <summary>Host ownership loss.</summary>
    private const string Owner = "owner";

    /// <summary>Stops the health probe at the first checkpoint following an urgent signal.</summary>
    /// <param name="signal">The event raised inside a simulated UI probe.</param>
    /// <param name="slice">The probe call at which the event is raised.</param>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    [Arguments(Hotkey, 1)]
    [Arguments(Request, 1)]
    [Arguments(Release, 1)]
    [Arguments(Owner, 1)]
    [Arguments(Hotkey, 3)]
    [Arguments(Request, 3)]
    [Arguments(Release, 3)]
    [Arguments(Owner, 3)]
    [Arguments(Hotkey, 6)]
    [Arguments(Request, 6)]
    [Arguments(Release, 6)]
    [Arguments(Owner, 6)]
    public async Task EmergencyDuringHealthProbe(string signal, int slice)
    {
        const int HostMessage = 0x8001;
        using var owner = Process.GetCurrentProcess();
        using var release = new ManualResetEvent(false);
        using var request = new ManualResetEvent(false);
        long now = 0;
        var probes = 0;
        var waits = 0;
        var revoked = false;
        var posts = 0;
        var operations = new GuardOperations
        {
            ValidateOwner = (_, _) => signal != Owner || probes < slice,
            Milliseconds = () => now,
            WaitForSignal = (_, _, _, timeout) =>
            {
                now += timeout;
                waits++;
                return waits == 1 ? RecoveryConstants.WaitTimeout : 0U;
            },
            EmergencyRequested = () => signal == Hotkey && probes >= slice,
            Responds = window =>
            {
                now += RecoveryConstants.ProbeSliceMilliseconds;
                probes++;
                if (probes == slice && signal is Request or Release)
                {
                    _ = (signal == Request ? request : release).Set();
                }

                return false;
            },
            PostMessage = (_, _, _, _) =>
            {
                revoked = release.WaitOne(0);
                posts++;
                return true;
            },
        };
        var result = RecoveryGuard.Observe(owner.SafeHandle, release, (owner.Id, 1, HostMessage), operations, request);
        await Assert.That(result).IsEqualTo(signal != Release);
        await Assert.That(probes).IsEqualTo(slice);
        await Assert.That(waits).IsEqualTo(1);
        await Assert.That(revoked).IsEqualTo(signal is Hotkey or Request);
        await Assert.That(posts).IsEqualTo(signal is Hotkey or Request ? 1 : 0);
        await Assert.That(now).IsEqualTo(RecoveryConstants.ProbeMilliseconds + (slice * RecoveryConstants.ProbeSliceMilliseconds));
    }
}
