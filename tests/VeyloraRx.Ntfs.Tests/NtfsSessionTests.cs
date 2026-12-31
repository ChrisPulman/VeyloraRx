// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Pipes;
using System.Security.Principal;
using VeyloraRx.Ntfs;

namespace VeyloraRx.Ntfs.Tests;

/// <summary>Exercises a private NTFS connection with real Windows client tokens.</summary>
public sealed class NtfsSessionTests
{
    /// <summary>Bounds all fixture I/O.</summary>
    private const int TimeoutSeconds = 10;

    /// <summary>Verifies a real file batch under the connected client token.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ChecksBatch()
    {
        const int DrivePrefix = 2;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        using var account = WindowsIdentity.GetCurrent();
        var endpoint = Guid.NewGuid();
        var drive = Environment.SystemDirectory[0];
        var directory = $@"{Environment.SystemDirectory[DrivePrefix..]}\";
        var parent = NtfsAccess.ResolveDirectory(drive, directory).GetValueOrDefault();
        var file = NtfsAccess.Resolve(drive, $"{directory}kernel32.dll").GetValueOrDefault();
        SecurityIdentifier? observed = null;
        var server = NtfsSession.ServeAsync(
            endpoint,
            (user, letter, token) =>
            {
                observed = user;
                return NtfsAccess.VerifyBatch(letter, directory, parent, [("kernel32.dll", file.Reference)], token) == 1;
            },
            timeout.Token);
        await using var client = Client(endpoint, TokenImpersonationLevel.Impersonation);
        await client.ConnectAsync(timeout.Token);
        await client.WriteAsync(System.Text.Encoding.ASCII.GetBytes($"VRX1{drive}"), timeout.Token);
        await Assert.That(await server).IsTrue();
        await Assert.That(observed).IsEqualTo(account.User);
    }

    /// <summary>Identification alone is insufficient even for the same user.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsIdentification()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        var endpoint = Guid.NewGuid();
        var server = NtfsSession.ServeAsync(endpoint, static (_, _, _) => throw new InvalidOperationException(), timeout.Token);
        await using var client = Client(endpoint, TokenImpersonationLevel.Identification);
        await client.ConnectAsync(timeout.Token);
        await client.WriteAsync("VRX1C"u8.ToArray(), timeout.Token);
        await Assert.That(async () => await server).Throws<UnauthorizedAccessException>();
        await Assert.That(static () => NtfsSession.RequireClient(null)).Throws<UnauthorizedAccessException>();
    }

    /// <summary>Rejects bad protocol versions and drive selectors.</summary>
    /// <param name="request">Malformed request.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("VRX0C")]
    [Arguments("VRX1:")]
    public async Task InvalidRequest(string request)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        var endpoint = Guid.NewGuid();
        var server = NtfsSession.ServeAsync(endpoint, static (_, _, _) => throw new InvalidOperationException(), timeout.Token);
        await using var client = Client(endpoint, TokenImpersonationLevel.Impersonation);
        await client.ConnectAsync(timeout.Token);
        await client.WriteAsync(System.Text.Encoding.ASCII.GetBytes(request), timeout.Token);
        await Assert.That(async () => await server).Throws<InvalidDataException>();
    }

    /// <summary>Checks the same server thread immediately following a synchronous impersonated callback.</summary>
    /// <param name="fail">Throw inside the verification boundary.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task RevertsIdentity(bool fail)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        var endpoint = Guid.NewGuid();
        await using var server = NtfsSession.Listen(endpoint);
        await using var client = Client(endpoint, TokenImpersonationLevel.Impersonation);
        var waiting = server.WaitForConnectionAsync(timeout.Token);
        await client.ConnectAsync(timeout.Token);
        await waiting;
        await client.WriteAsync("C"u8.ToArray(), timeout.Token);
        await server.ReadExactlyAsync(new byte[1], timeout.Token);
        var entered = false;
        var failed = false;
        var result = false;
        try
        {
            result = NtfsSession.Dispatch(
                server,
                'C',
                (_, _, _) =>
                {
                    using var thread = WindowsIdentity.GetCurrent(true);
                    entered = thread?.ImpersonationLevel == TokenImpersonationLevel.Impersonation;
                    return fail ? throw new InvalidDataException("fixture") : true;
                },
                timeout.Token);
        }
        catch (InvalidDataException)
        {
            failed = true;
        }

        using var restored = WindowsIdentity.GetCurrent(true);
        await Assert.That(restored).IsNull();
        await Assert.That(entered).IsTrue();
        await Assert.That(failed).IsEqualTo(fail);
        await Assert.That(result).IsEqualTo(!fail);
    }

    /// <summary>A partial or cancelled request never enters the verifier.</summary>
    /// <param name="cancel">Cancel the server while the token is incomplete.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task IncompleteRequest(bool cancel)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        var endpoint = Guid.NewGuid();
        var server = NtfsSession.ServeAsync(endpoint, static (_, _, _) => throw new InvalidOperationException(), timeout.Token);
        await using (var client = Client(endpoint, TokenImpersonationLevel.Impersonation))
        {
            await client.ConnectAsync(timeout.Token);
            await client.WriteAsync("VRX1"u8.ToArray(), timeout.Token);
            if (cancel)
            {
                await timeout.CancelAsync();
                await Assert.That(async () => await server).Throws<OperationCanceledException>();
                return;
            }
        }

        await Assert.That(async () => await server).Throws<EndOfStreamException>();
    }

    /// <summary>Attaches only to the test-owned server.</summary>
    /// <param name="endpoint">Test endpoint.</param>
    /// <param name="level">Client impersonation policy.</param>
    /// <returns>Owned local client.</returns>
    private static NamedPipeClientStream Client(Guid endpoint, TokenImpersonationLevel level) =>
        new(".", NtfsSession.Name(endpoint), NtfsSession.ClientRights, PipeOptions.Asynchronous, level, HandleInheritability.None);
}
