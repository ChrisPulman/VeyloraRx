// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;
using VeyloraRx.Ipc;

namespace VeyloraRxCtl;

/// <summary>Formats local commands and forwards validated topics to a running shell.</summary>
internal static class Program
{
    /// <summary>Protocol failure status.</summary>
    private const string ErrorStatus = "error";

    /// <summary>Invalid client input code.</summary>
    private const string InvalidUsage = "invalid_usage";

    /// <summary>Executes one console request.</summary>
    /// <param name="args">CLI arguments.</param>
    /// <returns>Zero for a successful command.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task<int> Main(string[] args) => ExecuteAsync(args, Console.Out, IpcClient.SendAsync);

    /// <summary>Parses one request and writes one human-readable result or JSON envelope.</summary>
    /// <param name="args">Command arguments.</param>
    /// <param name="output">Destination for the response.</param>
    /// <param name="send">Transport for a validated request.</param>
    /// <returns>The process exit code.</returns>
    internal static async Task<int> ExecuteAsync(string[] args, TextWriter output, Func<IpcRequest, CancellationToken, ValueTask<IpcResponse>> send)
    {
        var json = args.AsSpan().Contains("--json");
        var arguments = json ? Array.FindAll(args, static item => item != "--json") : args;
        var command = arguments.Length == 0 ? "help" : arguments[0];
        var (response, exitCode) = await RouteAsync(command, arguments, send).ConfigureAwait(false);
        var text = json ? IpcProtocol.FormatResponse(response) : response.Error?.Message ?? response.Result ?? response.Status;
        await output.WriteLineAsync(text).ConfigureAwait(false);
        return exitCode;
    }

    /// <summary>Chooses a local result or a transport operation.</summary>
    /// <param name="command">Requested topic.</param>
    /// <param name="arguments">Arguments without output flags.</param>
    /// <param name="send">The injected local transport.</param>
    /// <returns>The correlated result and exit status.</returns>
    private static async ValueTask<(IpcResponse Response, int ExitCode)> RouteAsync(string command, string[] arguments, Func<IpcRequest, CancellationToken, ValueTask<IpcResponse>> send)
    {
        const int InvalidUsageExitCode = 2;
        var requestId = Guid.NewGuid().ToString("N");

        IpcResponse response;

        var exitCode = 0;

        if (arguments.Length > 1 && IsLocalTopic(command))
        {
            response = new(requestId, ErrorStatus, Error: new(InvalidUsage, "This topic does not accept arguments."));
            exitCode = InvalidUsageExitCode;
        }
        else if (command is "help" or "--help" or "-h")
        {
            response = new(requestId, "ok", Result: $"VeyloraRxCtl <topic> [arguments] [--json]\nTopics: {CommandTopics.Topics}\n"
                + "Use files for compact browsing, files window for a separate Explorer, or search /name for connected drives.\n"
                + "Use folder <id> for this-pc, downloads, documents, pictures, videos, music, desktop, recycle-bin, network-folder, control-panel,\n"
                + "apps-folder, windows-tools, network-connections, printers-folder, fonts-folder, libraries, profile, recent-items, send-to or startup-folder.\n"
                + "Use settings-page <id> for Windows Settings, such as display, network-wifi or taskbar. Use access ms-settings: to browse.\n"
                + "Use tool <id> for Windows tools such as device-manager, event-viewer or resource-monitor. Use access native: to browse.\n"
                + "Use panel <id> for Windows Control Panel items, such as folder-options or indexing-options. Use access panel: to browse them.\n"
                + "Run and search open the launcher. Commands contact the running shell. Start VeyloraRx.exe when stopped. Recovery: VeyloraRx.exe --restore. No retries after timeout.");
        }
        else if (command is "version" or "--version")
        {
            response = new(requestId, "ok", Result: "VeyloraRxCtl protocol 1");
        }
        else if (!CommandTopics.TryParse(command, out var topic))
        {
            response = new(requestId, ErrorStatus, Error: new(InvalidUsage, "Unknown topic. Use VeyloraRxCtl help."));
            exitCode = InvalidUsageExitCode;
        }
        else if (!CommandTopics.Validate(topic, arguments.AsSpan(1)))
        {
            response = new(requestId, ErrorStatus, Error: new(InvalidUsage, "Unsupported arguments for this topic. Use VeyloraRxCtl help."));
            exitCode = InvalidUsageExitCode;
        }
        else
        {
            return await ForwardAsync(new(1, requestId, command, arguments[1..]), send).ConfigureAwait(false);
        }

        return (response, exitCode);
    }

    /// <summary>Checks topics handled without contacting the shell.</summary>
    /// <param name="command">The requested topic.</param>
    /// <returns>Whether the command is local.</returns>
    private static bool IsLocalTopic(string command) => command is "help" or "--help" or "-h" or "version" or "--version";

    /// <summary>Sends exactly one request and never repeats an operation after a timeout.</summary>
    /// <param name="request">Validated client envelope.</param>
    /// <param name="send">Local transport.</param>
    /// <returns>The response and process status.</returns>
    private static async ValueTask<(IpcResponse Response, int ExitCode)> ForwardAsync(IpcRequest request, Func<IpcRequest, CancellationToken, ValueTask<IpcResponse>> send)
    {
        try
        {
            const int TimeoutSeconds = 5;
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
            var reply = await send(request, deadline.Token).AsTask().WaitAsync(deadline.Token).ConfigureAwait(false);
            return (reply, reply.Status is "ok" or "handed_off" or "pending" ? 0 : 1);
        }
        catch (Exception exception) when (exception is InvalidDataException or JsonException or EndOfStreamException)
        {
            var error = new IpcError("protocol_error", "Invalid shell exchange. Check the command outcome before retrying.");
            return (new(request.RequestId, ErrorStatus, Error: error), 1);
        }
        catch (Exception exception) when (exception is IOException or OperationCanceledException or UnauthorizedAccessException)
        {
            var (code, message) = exception switch
            {
                OperationCanceledException => ("timed_out", "Shell request timed out. The operation was not retried."),
                UnauthorizedAccessException => ("access_denied", "Access to the current shell endpoint was denied."),
                _ => ("not_running", "Shell unavailable. Launch VeyloraRx.exe or use VeyloraRx.exe --restore."),
            };
            return (new(request.RequestId, ErrorStatus, Error: new(code, message)), 1);
        }
    }
}
