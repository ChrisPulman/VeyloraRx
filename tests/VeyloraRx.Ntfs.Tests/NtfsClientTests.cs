// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.IO.Pipes;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;
using VeyloraRx.Ntfs;

namespace VeyloraRx.Ntfs.Tests;

/// <summary>Checks both ends of an isolated NTFS service rendezvous without installing a service.</summary>
public sealed class NtfsClientTests
{
    /// <summary>Test timeout.</summary>
    private const int TimeoutSeconds = 10;

    /// <summary>Checks that both service outcomes survive a private handoff.</summary>
    /// <param name="allow">Expected verifier outcome.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task PrivateHandoff(bool allow)
    {
        using var process = Process.GetCurrentProcess();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        var endpoint = Guid.NewGuid();
        var server = NtfsSession.OfferAsync(endpoint, (_, drive, _) => drive == 'C' && allow, timeout.Token);
        var result = await NtfsClient.VerifyAsync(endpoint, 'C', (uint)process.SessionId, () => (uint)process.Id, timeout.Token);
        await Assert.That(result).IsEqualTo(allow);
        await Assert.That(await server).IsEqualTo(allow);
    }

    /// <summary>Demonstrates that stale server identity results in EOF without a drive request.</summary>
    /// <param name="restart">Simulates service loss after the first lookup.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task RejectsWrongOwner(bool restart)
    {
        using var process = Process.GetCurrentProcess();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        var endpoint = Guid.NewGuid();
        await using var server = NtfsSession.Listen(endpoint);
        var connected = server.WaitForConnectionAsync(timeout.Token);
        var lookups = 0;
        var session = restart ? (uint)process.SessionId : uint.MaxValue;
        var sending = NtfsClient.VerifyAsync(endpoint, 'C', session, () => Interlocked.Increment(ref lookups) == 1 ? (uint)process.Id : 0, timeout.Token);
        await connected;
        await Assert.That(async () => await sending).Throws<UnauthorizedAccessException>();
        await Assert.That(await server.ReadAsync(new byte[1], timeout.Token)).IsEqualTo(0);
    }

    /// <summary>Simulates a service restart between the private connection and request write.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsRestartDuringHandoff()
    {
        const int FinalLookup = 4;
        using var process = Process.GetCurrentProcess();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        var endpoint = Guid.NewGuid();
        var offer = Guid.NewGuid();
        await using var discovery = NtfsSession.Listen(endpoint);
        await using var request = NtfsSession.Listen(offer);
        var connected = discovery.WaitForConnectionAsync(timeout.Token);
        var lookups = 0;
        var sending = NtfsClient.VerifyAsync(
            endpoint,
            'C',
            (uint)process.SessionId,
            () => Interlocked.Increment(ref lookups) < FinalLookup ? (uint)process.Id : 0,
            timeout.Token);
        await connected;
        var attached = request.WaitForConnectionAsync(timeout.Token);
        await discovery.WriteAsync(offer.ToByteArray(), timeout.Token);
        await attached;
        await Assert.That(async () => await sending).Throws<UnauthorizedAccessException>();
        await Assert.That(await request.ReadAsync(new byte[1], timeout.Token)).IsEqualTo(0);
    }

    /// <summary>Checks live server process handles and a failed wait before sending.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsInvalidHandles()
    {
        using var process = Process.GetCurrentProcess();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        var endpoint = Guid.NewGuid();
        await using var server = NtfsSession.Listen(endpoint);
        var connected = server.WaitForConnectionAsync(timeout.Token);
        await using var client = new NamedPipeClientStream(
            ".",
            NtfsSession.Name(endpoint),
            NtfsSession.ClientRights,
            PipeOptions.Asynchronous,
            TokenImpersonationLevel.Identification,
            HandleInheritability.None);
        await client.ConnectAsync(timeout.Token);
        await connected;
        var pid = (uint)process.Id;
        var session = (uint)process.SessionId;
        using var invalid = new SafePipeHandle(0, false);
        using var exited = new SafeProcessHandle(0, false);
        await Assert.That(NtfsSession.ClientProcess(invalid)).IsEqualTo(0U);
        await Assert.That(() => NtfsSession.RequireSameClient(server.SafePipeHandle, 0)).Throws<UnauthorizedAccessException>();
        await Assert.That(() => NtfsSession.RequireSameClient(server.SafePipeHandle, uint.MaxValue)).Throws<UnauthorizedAccessException>();
        await Assert.That(NtfsClient.IsServer(invalid, pid, session)).IsFalse();
        await Assert.That(NtfsClient.IsServer(client.SafePipeHandle, 0, session)).IsFalse();
        await Assert.That(() => NtfsClient.Authenticate(client, pid, session, () => pid, exited)).Throws<UnauthorizedAccessException>();
    }

    /// <summary>Rejects missing, stopped, shared and unopenable service processes.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsUnavailableService()
    {
        const uint OwnProcess = 0x10;
        const uint Shared = 0x20;
        const uint Running = 4;
        const uint Stopped = 1;
        await Assert.That(NtfsService.Running(OwnProcess, Running, 1)).IsEqualTo(1U);
        await Assert.That(NtfsService.Running(OwnProcess, Stopped, 1)).IsEqualTo(0U);
        await Assert.That(NtfsService.Running(Shared, Running, 1)).IsEqualTo(0U);
        await Assert.That(NtfsService.Lookup("missing", static (_, _, _) => 0)).IsEqualTo(0U);
        await Assert.That(NtfsService.Lookup(Guid.NewGuid().ToString("N"), NtfsService.NativeMethods.OpenSCManager)).IsEqualTo(0U);
        await Assert.That(NtfsService.Query(0)).IsEqualTo(0U);
        _ = NtfsService.Lookup("EventLog", NtfsService.NativeMethods.OpenSCManager);
        await Assert.That(await NtfsClient.VerifyAsync(Guid.NewGuid(), 'C', 0, static () => uint.MaxValue, CancellationToken.None)).IsFalse();
        await Assert.That(await NtfsClient.VerifyAsync(Guid.NewGuid(), 'C', 0, static () => 0, CancellationToken.None)).IsFalse();
        await Assert.That(static async () => await NtfsClient.VerifyAsync(':', CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static async () => await NtfsClient.VerifyAsync('C', new(true))).Throws<OperationCanceledException>();
        _ = NtfsService.ProcessId();
    }
}
