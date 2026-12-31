// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using Microsoft.Win32.SafeHandles;

namespace VeyloraRx.Ipc.Tests;

/// <summary>Tests native identity rejection without changing the desktop or user token.</summary>
public sealed class IdentityTests
{
    /// <summary>Restricts endpoint overrides to local test-owned pipe names.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task RestrictsIsolatedEndpointNames()
    {
        const string TestEndpoint = "VeyloraRx.Tests.valid";
        const int MaximumNameLength = 200;
        await Assert.That(IpcServer.ValidateIsolatedEndpoint(null)).IsNull();
        await Assert.That(IpcServer.ValidateIsolatedEndpoint(TestEndpoint)).IsEqualTo(TestEndpoint);
        foreach (var name in new[] { "other", $"VeyloraRx.Tests.{new string('x', MaximumNameLength)}", "VeyloraRx.Tests.a/b", "VeyloraRx.Tests.a\\b", "VeyloraRx.Tests.a:b", "VeyloraRx.Tests.a\0b" })
        {
            await Assert.That(() => IpcServer.ValidateIsolatedEndpoint(name)).Throws<ArgumentException>();
        }
    }

    /// <summary>Rejects identities without a user or a valid authentication token.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task RejectsMissingIdentity()
    {
        await Assert.That(static () => Endpoint.RequireUser(null)).Throws<InvalidOperationException>();
        using var invalidToken = new SafeAccessTokenHandle(IntPtr.Zero);
        await Assert.That(() => Endpoint.GetLogonId(invalidToken)).Throws<Win32Exception>();
        using var invalidPipe = new SafePipeHandle(IntPtr.Zero, false);
        await Assert.That(IpcServer.IsClientInSession(invalidPipe, 0)).IsFalse();
        await Assert.That(IpcClient.IsServerInSession(invalidPipe, 0)).IsFalse();
    }

    /// <summary>Checks native session matching on an isolated test-only pipe.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task RejectsOtherSession()
    {
        var name = $"VeyloraRx.Tests.{Guid.NewGuid():N}";
        await using var server = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        await using var client = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        const int TimeoutSeconds = 5;
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        var connected = server.WaitForConnectionAsync(cancellation.Token);
        await client.ConnectAsync(cancellation.Token);
        await connected;
        using var process = Process.GetCurrentProcess();
        await Assert.That(IpcServer.IsClientInSession(server.SafePipeHandle, process.SessionId)).IsTrue();
        await Assert.That(IpcServer.IsClientInSession(server.SafePipeHandle, -1)).IsFalse();
        await Assert.That(IpcClient.IsServerInSession(client.SafePipeHandle, process.SessionId)).IsTrue();
        await Assert.That(IpcClient.IsServerInSession(client.SafePipeHandle, -1)).IsFalse();
    }

    /// <summary>A wrong server session is rejected before even a frame header reaches the server.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task RejectsServerBeforeWritingPayload()
    {
        var name = $"VeyloraRx.Tests.{Guid.NewGuid():N}";
        await using var server = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        const int TimeoutSeconds = 5;
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        var connected = server.WaitForConnectionAsync(cancellation.Token);
        var sending = IpcClient.SendAsync(new(1, "secret", "status", []), name, -1, cancellation.Token).AsTask();
        await connected;
        await Assert.That(async () => await sending).Throws<UnauthorizedAccessException>();
        await Assert.That(await server.ReadAsync(new byte[1], cancellation.Token)).IsEqualTo(0);
    }

    /// <summary>Cancellation does not contact a live logon endpoint.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task CancelsBeforeConnecting()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(async () => await IpcClient.SendAsync(new(1, "cancel", "status", []), cancellation.Token)).Throws<OperationCanceledException>();
    }
}
