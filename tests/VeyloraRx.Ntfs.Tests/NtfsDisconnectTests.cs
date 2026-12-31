// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.IO.Pipes;
using System.Security.Principal;
using VeyloraRx.Ntfs;

namespace VeyloraRx.Ntfs.Tests;

/// <summary>Verifies loss of either endpoint without installing a service or reading a drive.</summary>
public sealed class NtfsDisconnectTests
{
    /// <summary>Bounds all test waits below the inventory deadline.</summary>
    private const int Seconds = 10;

    /// <summary>Bytes in a private endpoint identifier.</summary>
    private const int IdentifierSize = 16;

    /// <summary>Gets the protocol request for the simulated drive.</summary>
    private static ReadOnlySpan<byte> DriveRequest => "VRX1C"u8;

    /// <summary>Keeps discovery connected until the server cancels its outstanding monitor read.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task ServerCompletesBeforeClientDisconnects()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(Seconds));
        var token = deadline.Token;
        var endpoint = Guid.NewGuid();
        var server = NtfsSession.OfferAsync(endpoint, static (_, drive, _) => drive == 'C', token);
        await using var discovery = Client(endpoint, TokenImpersonationLevel.Identification);
        await discovery.ConnectAsync(token);
        var buffer = new byte[IdentifierSize];
        await discovery.ReadExactlyAsync(buffer, token);
        await using var request = Client(new(buffer), TokenImpersonationLevel.Impersonation);
        await request.ConnectAsync(token);
        await request.WriteAsync(DriveRequest.ToArray(), token);
        await request.ReadExactlyAsync(buffer.AsMemory(0, 1), token);
        await Assert.That(buffer[0]).IsEqualTo((byte)1);
        await Assert.That(await server.WaitAsync(token)).IsTrue();
        await Assert.That(await discovery.ReadAsync(buffer, token)).IsZero();
        await Assert.That(token.IsCancellationRequested).IsFalse();
    }

    /// <summary>Checks that abandoned discovery cancels an active builder before a private reply.</summary>
    /// <param name="unexpected">Write an illegal byte instead of disconnecting.</param>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task InterruptsPrivateBuilder(bool unexpected)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(Seconds));
        var token = deadline.Token;
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var endpoint = Guid.NewGuid();
        var server = NtfsSession.OfferPagesAsync(
            endpoint,
            (_, _, lifetime) =>
            {
                started.SetResult();
                _ = lifetime.WaitHandle.WaitOne();
                lifetime.ThrowIfCancellationRequested();
                return null;
            },
            token);
        await using var discovery = Client(endpoint, TokenImpersonationLevel.Identification);
        await discovery.ConnectAsync(token);
        var buffer = new byte[IdentifierSize];
        await discovery.ReadExactlyAsync(buffer, token);
        await using var request = Client(new(buffer), TokenImpersonationLevel.Impersonation);
        await request.ConnectAsync(token);
        await request.WriteAsync(DriveRequest.ToArray(), token);
        await started.Task.WaitAsync(token);
        if (unexpected)
        {
            await discovery.WriteAsync(buffer.AsMemory(0, 1), token);
            await Assert.That(async () => await server).Throws<InvalidDataException>();
        }
        else
        {
            await discovery.DisposeAsync();
            await Assert.That(async () => await server).Throws<OperationCanceledException>();
        }

        await Assert.That(token.IsCancellationRequested).IsFalse();
        await Assert.That(await request.ReadAsync(buffer, token)).IsZero();
    }

    /// <summary>Abandons an in-flight fetch and immediately reuses its first-instance discovery name.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task CancelThenReconnect()
    {
        using var process = Process.GetCurrentProcess();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(Seconds));
        using var pass = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var endpoint = Guid.NewGuid();
        var server = NtfsSession.OfferPagesAsync(
            endpoint,
            (_, _, lifetime) =>
            {
                started.SetResult();
                _ = lifetime.WaitHandle.WaitOne();
                lifetime.ThrowIfCancellationRequested();
                return null;
            },
            deadline.Token);
        var client = Fetch(pass.Token);
        await started.Task.WaitAsync(deadline.Token);
        await pass.CancelAsync();
        await Assert.That(async () => await client).Throws<OperationCanceledException>();
        await Assert.That(async () => await server).Throws<OperationCanceledException>();
        var next = NtfsSession.OfferPagesAsync(endpoint, static (_, _, _) => new NtfsImage(1, (1, 1), [[1]]), deadline.Token);
        var image = await Fetch(deadline.Token);
        await Assert.That(await next).IsTrue();
        await Assert.That(image!.Serial).IsEqualTo(1U);

        Task<NtfsImage?> Fetch(CancellationToken token) =>
            NtfsClient.FetchAsync(endpoint, 'C', IdentifierSize, (uint)process.SessionId, () => (uint)process.Id, token);
    }

    /// <summary>Checks the desktop and server keep a verified generation alive beyond handshake expiry.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task InventoryOutlivesHandshake()
    {
        using var process = Process.GetCurrentProcess();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(Seconds));
        var endpoint = Guid.NewGuid();
        var server = NtfsSession.OfferPagesAsync(
            endpoint,
            static (_, _, lifetime) =>
            {
                _ = lifetime.WaitHandle.WaitOne(TimeSpan.FromSeconds(NtfsSession.TransportSeconds + 1));
                lifetime.ThrowIfCancellationRequested();
                return new NtfsImage(1, (1, 1), [[1]]);
            },
            deadline.Token);
        var image = await NtfsClient.FetchAsync(endpoint, 'C', IdentifierSize, (uint)process.SessionId, () => (uint)process.Id, deadline.Token);
        await Assert.That(await server).IsTrue();
        await Assert.That(image!.Pages[0][0]).IsEqualTo((byte)1);
    }

    /// <summary>Checks that a valid request followed by server loss cannot produce a partial image.</summary>
    /// <param name="accepted">Whether the service begins an accepted response.</param>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task BrokenReply(bool accepted)
    {
        const int RequestSize = 5;
        using var process = Process.GetCurrentProcess();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(Seconds));
        var token = deadline.Token;
        var endpoint = Guid.NewGuid();
        var offer = Guid.NewGuid();
        await using var discovery = NtfsSession.Listen(endpoint);
        var connected = discovery.WaitForConnectionAsync(token);
        var client = NtfsClient.FetchAsync(endpoint, 'C', IdentifierSize, (uint)process.SessionId, () => (uint)process.Id, token);
        await connected;
        await using (var request = NtfsSession.Listen(offer))
        {
            var ready = request.WaitForConnectionAsync(token);
            await discovery.WriteAsync(offer.ToByteArray(), token);
            await ready;
            var query = new byte[RequestSize];
            await request.ReadExactlyAsync(query, token);
            await Assert.That(query.AsSpan().SequenceEqual(DriveRequest)).IsTrue();
            if (accepted)
            {
                query[0] = 1;
                await request.WriteAsync(query, token);
            }
        }

        await Assert.That(async () => await client).Throws<EndOfStreamException>();
    }

    /// <summary>Creates a single client with the required Windows access level.</summary>
    /// <param name="endpoint">Private test identifier.</param>
    /// <param name="level">Connection capability.</param>
    /// <returns>Unconnected client.</returns>
    private static NamedPipeClientStream Client(Guid endpoint, TokenImpersonationLevel level) =>
        new(".", NtfsSession.Name(endpoint), NtfsSession.ClientRights, PipeOptions.Asynchronous, level, HandleInheritability.None);
}
