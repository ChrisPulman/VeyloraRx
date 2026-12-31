// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Ipc;
using VeyloraRx.Recovery;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx.Tests;

/// <summary>Exercises recovery commands crossing from a worker into the owner queue.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Preserves an independent reveal arriving between the first visible frame and takeover.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Startup_RevealAfterFirstFrame_NeverArmsGuard()
    {
        var trace = await SessionTrace(static () =>
        {
            using var root = new SessionRoot();
            using var probe = new GuardProbe { Ready = true };
            using var recovery = new RecoverySession(probe);
            using var model = new ShellModel(root.Path, root.Path);
            using var request = new ManualResetEvent(false);
            var options = root.Options(probe);
            using var host = new Desktop(model, recovery, layout: probe) { RevealRequest = request, StartTicks = _ => request.Set(), IndexOptions = options.Index, CommandEndpoint = options.Endpoint };
            PostQuitMessage(0);
            _ = host.Run(false);
            return [Call(host, StatusCommand), (probe.Armed == 0 && !probe.Hidden).ToString()];
        });
        await Assert.That(trace).IsEqualTo("revealed|True");
    }

    /// <summary>Checks a pending independent request before Resume and during layout in both desktop modes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ExternalReveal_BeforeResumeOrLayout_StaysLatched()
    {
        var trace = await SessionTrace(static () =>
        {
            using var root = new SessionRoot();
            using var probe = new GuardProbe { Ready = true };
            using var recovery = new RecoverySession(probe);
            using var model = new ShellModel(root.Path, root.Path);
            using var request = new ManualResetEvent(false);
            using var host = new Desktop(model, recovery, layout: probe) { RevealRequest = request };
            host.Prepare(false);
            _ = request.Set();
            _ = SendMessage(host.Bar, ApplyLayout, 0, 0);
            var first = Call(host, StatusCommand);
            _ = request.Set();
            _ = SendMessage(host.Bar, ApplyLayout, 0, 0);
            _ = Call(host, ResumeCommand);
            var second = Call(host, StatusCommand);
            _ = Call(host, ResumeCommand);
            return [first, second, Call(host, StatusCommand)];
        });
        await Assert.That(trace).IsEqualTo("revealed|revealed|takeover");
    }

    /// <summary>Checks a reentrant callback before the first registration is published and revocation during the second.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task LowerEdge_RevocationDuringRegistration_ReleasesBothClaims()
    {
        const int DockClaim = 2;
        var trace = await SessionTrace(static () =>
        {
            using var root = new SessionRoot();
            using var probe = new GuardProbe { Ready = true };
            using var recovery = new RecoverySession(probe);
            using var model = new ShellModel(root.Path, root.Path);
            using var host = new Desktop(model, recovery, layout: probe);
            host.Prepare(false);
            _ = Call(host, RevealCommand);
            probe.DuringRegister = () =>
            {
                if (probe.Registered == DockClaim)
                {
                    probe.Ready = false;
                }
                else
                {
                    _ = SendMessage(host.Bar, AppBarChangedMessage, 1, 0);
                }
            };
            _ = Call(host, ResumeCommand);
            return [Call(host, StatusCommand), (probe.Registered == DockClaim && probe.Reserved.Count == 0 && !probe.Hidden).ToString()];
        });
        await Assert.That(trace).IsEqualTo("revealed|True");
    }

    /// <summary>Verifies a queued Resume cannot revoke a newer Reveal, while a fresh request works.</summary>
    /// <param name="independent">Whether the new signal arrives before its window notification.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Resume_NewerRevealBeforeDispatch_RequiresFreshRequest(bool independent)
    {
        const string Resume = "resume";
        Task<IpcResponse>? stale = null;
        Task<IpcResponse>? fresh = null;
        var trace = await SessionTrace(() =>
        {
            using var root = new SessionRoot();
            using var probe = new GuardProbe { Ready = true };
            using var recovery = new RecoverySession(probe);
            using var model = new ShellModel(root.Path, root.Path);
            using var request = new ManualResetEvent(false);
            using var host = new Desktop(model, recovery, layout: probe) { RevealRequest = request };
            host.Prepare(false);
            _ = Call(host, RevealCommand);
            stale = host.ReceiveAsync(new(1, "stale", Resume, []), CancellationToken.None).AsTask();
            if (independent)
            {
                _ = request.Set();
            }
            else
            {
                _ = Call(host, RevealCommand);
            }

            host.Drain();
            var native = Call(host, "status");
            var arms = probe.Armed;
            fresh = host.ReceiveAsync(new(1, "fresh", Resume, []), CancellationToken.None).AsTask();
            host.Drain();
            return [native, arms.ToString(System.Globalization.CultureInfo.InvariantCulture), Call(host, "status")];
        });
        await Assert.That(trace).IsEqualTo("revealed|0|takeover");
        await Assert.That((await stale!).Error?.Code).IsEqualTo("superseded");
        await Assert.That((await fresh!).Status).IsEqualTo("ok");
    }
}
