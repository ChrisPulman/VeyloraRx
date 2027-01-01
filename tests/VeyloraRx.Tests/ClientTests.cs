// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using Client = VeyloraRxCtl.Program;

namespace VeyloraRx.Tests;

/// <summary>Verifies exit codes and output for local commands and remote responses.</summary>
public sealed class ClientTests
{
    /// <summary>Queries the local client version.</summary>
    private const string VersionTopic = "version";

    /// <summary>Queries shell status.</summary>
    private const string StatusTopic = "status";

    /// <summary>Selects structured output.</summary>
    private const string JsonFormat = "--json";

    /// <summary>Local help flag, invalid as a destination identifier.</summary>
    private const string HelpSwitch = "--help";

    /// <summary>Forwards new UI topics and rejects invalid combinations before transport.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task ValidatesArgumentsBeforeTransport()
    {
        const int UsageError = 2;
        await using var buffer = new StringWriter(CultureInfo.InvariantCulture);
        foreach (var topic in new[] { "layouts", "clipboard", "shelf", "calendar", "help-panel", "access", "performance", "plans", "pins" })
        {
            await Assert.That(await Client.ExecuteAsync([topic], buffer, static (r, _) => new(new VeyloraRx.Ipc.IpcResponse(r.RequestId, "ok", Result: r.Command)))).IsEqualTo(0);
        }

        await Assert.That(await Client.ExecuteAsync(["access", "find", "button"], buffer, static (r, token) =>
        {
            token.ThrowIfCancellationRequested();
            return new(new VeyloraRx.Ipc.IpcResponse(r.RequestId, "ok", Result: string.Join(' ', r.Arguments)));
        })).IsEqualTo(0);
        await Assert.That(buffer.ToString()).Contains("find button");
        foreach (var destination in new[] { "folder", "panel", "settings-page", "tool" })
        {
            await Assert.That(await Client.ExecuteAsync([destination, HelpSwitch, JsonFormat], buffer, static (_, _) => throw new InvalidOperationException())).IsEqualTo(UsageError);
        }

        foreach (var topic in new[] { "help", HelpSwitch, "-h", VersionTopic, "--version", StatusTopic, "stop", "windows", "layouts", "clipboard", "theme", "performance", "plans", "pins" })
        {
            await Assert.That(await Client.ExecuteAsync([topic, "one", "two"], buffer, static (_, _) => throw new InvalidOperationException())).IsEqualTo(UsageError);
        }

        foreach (var topic in new[] { "help", HelpSwitch, "-h", VersionTopic, "--version" })
        {
            await Assert.That(await Client.ExecuteAsync([topic], buffer, static (_, _) => throw new InvalidOperationException())).IsEqualTo(0);
        }
    }

    /// <summary>Reports distinct transport failures without retrying the request.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task ReportsTransportFailures()
    {
        await using var buffer = new StringWriter(CultureInfo.InvariantCulture);
        await Assert.That(await Client.ExecuteAsync([StatusTopic, JsonFormat], buffer, static (_, _) => throw new IOException())).IsEqualTo(1);
        await Assert.That(buffer.ToString()).Contains("not_running");
        _ = buffer.GetStringBuilder().Clear();
        await Assert.That(await Client.ExecuteAsync([StatusTopic, JsonFormat], buffer, static (_, _) => throw new OperationCanceledException())).IsEqualTo(1);
        await Assert.That(buffer.ToString()).Contains("timed_out");
        _ = buffer.GetStringBuilder().Clear();
        await Assert.That(await Client.ExecuteAsync([StatusTopic, JsonFormat], buffer, static (_, _) => throw new UnauthorizedAccessException())).IsEqualTo(1);
        await Assert.That(buffer.ToString()).Contains("access_denied");
    }

    /// <summary>Reports an invalid exchange without replaying a potentially completed command.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task InvalidExchange()
    {
        Exception[] failures = [new InvalidDataException(), new System.Text.Json.JsonException(), new EndOfStreamException()];
        foreach (var failure in failures)
        {
            var attempts = 0;
            await using var buffer = new StringWriter(CultureInfo.InvariantCulture);
            var exit = await Client.ExecuteAsync([StatusTopic, JsonFormat], buffer, (_, _) =>
            {
                attempts++;
                throw failure;
            });
            await Assert.That(exit).IsEqualTo(1);
            await Assert.That(attempts).IsEqualTo(1);
            await Assert.That(buffer.ToString()).Contains("protocol_error");
        }
    }

    /// <summary>Uses only the in-memory transport for commands that can change shell state.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task Commands()
    {
        const int UsageError = 2;
        const string Json = JsonFormat;
        const string Status = StatusTopic;
        await Assert.That(await Client.Main([VersionTopic])).IsEqualTo(0);
        await using var buffer = new StringWriter(CultureInfo.InvariantCulture);
        await Assert.That(await Client.ExecuteAsync([], buffer, static (_, _) => throw new IOException())).IsEqualTo(0);
        await Assert.That(await Client.ExecuteAsync(["unknown", Json], buffer, static (_, _) => throw new IOException())).IsEqualTo(UsageError);
        await Assert.That(await Client.ExecuteAsync([Status], buffer, static (_, _) => throw new IOException())).IsEqualTo(1);
        await Assert.That(await Client.ExecuteAsync([Status], buffer, static (_, _) => throw new OperationCanceledException())).IsEqualTo(1);
        await Assert.That(await Client.ExecuteAsync([Status], buffer, static (_, _) => throw new UnauthorizedAccessException())).IsEqualTo(1);
        await Assert.That(() => Client.ExecuteAsync([Status], buffer, static (_, _) => throw new InvalidOperationException())).Throws<InvalidOperationException>();
        await Assert.That(await Client.ExecuteAsync([Status, Json], buffer, static (r, _) => new(new VeyloraRx.Ipc.IpcResponse(r.RequestId, "ok")))).IsEqualTo(0);
        await Assert.That(await Client.ExecuteAsync(
            ["search", "Demo"],
            buffer,
            static (r, _) => new(new VeyloraRx.Ipc.IpcResponse(r.RequestId, "handed_off", Result: r.Arguments[0])))).IsEqualTo(0);
        await Assert.That(await Client.ExecuteAsync([Status], buffer, static (r, _) => new(new VeyloraRx.Ipc.IpcResponse(r.RequestId, "pending")))).IsEqualTo(0);
        await Assert.That(await Client.ExecuteAsync([Status], buffer, static (r, _) => new(new VeyloraRx.Ipc.IpcResponse(r.RequestId, "error")))).IsEqualTo(1);
        await Assert.That(buffer.ToString()).Contains("Demo");
        await Assert.That(buffer.ToString()).Contains("invalid_usage");
        await Assert.That(buffer.ToString()).Contains("unavailable");
    }
}
