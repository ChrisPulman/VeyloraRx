// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using System.Text.Json;
using VeyloraRx.Controls;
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

        if (command is "destinations" or "shortcuts")
        {
            return Discover(requestId, arguments.AsSpan(1), command == "shortcuts");
        }

        if (arguments.Length > 1 && IsArgumentFreeTopic(command))
        {
            response = new(requestId, ErrorStatus, Error: new(InvalidUsage, "This topic does not accept arguments."));
            exitCode = InvalidUsageExitCode;
        }
        else if (IsHelp(command))
        {
            response = new(requestId, "ok", Result: $"VeyloraRxCtl <topic> [arguments] [--json]\nTopics: {CommandTopics.Topics}\n"
                + "Use files for compact browsing, files window for a separate Explorer, or search /name for connected drives.\n"
                + "Use destinations [category] [filter] to list Windows commands locally. Categories: folder, panel, settings-page, tool.\n"
                + "Use keys [filter] for launcher and file shortcuts, or type ? followed by a filter in Search.\n"
                + "Use shortcuts [filter] to list keys offline. Use access id:<id> to preview a single action before activating it.\n"
                + "Use settings-page <id> for Windows Settings, such as display, network-wifi or taskbar. Use access ms-settings: to browse.\n"
                + "Use tool <id> for Windows tools such as device-manager, event-viewer or resource-monitor. Use access native: to browse.\n"
                + "Use panel <id> for Windows Control Panel items, such as folder-options or indexing-options. Use access panel: to browse them.\n"
                + "Run and search open the launcher. Destination listings, help and version work offline. Other commands contact the running shell.\n"
                + "Start VeyloraRx.exe when stopped. Recovery: VeyloraRx.exe --restore. No retries after timeout.");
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

    /// <summary>Lists trusted Windows routes locally without starting a shell or opening a destination.</summary>
    /// <param name="requestId">Local response identifier.</param>
    /// <param name="arguments">Optional destination category and search words.</param>
    /// <param name="shortcuts">Whether to list interactive keyboard previews.</param>
    /// <returns>One command and title per line, or a usage error.</returns>
    private static (IpcResponse Response, int ExitCode) Discover(string requestId, ReadOnlySpan<string> arguments, bool shortcuts)
    {
        const int UsageError = 2;
        if (!CommandTopics.Validate(CommandTopic.Access, arguments))
        {
            return (new(requestId, ErrorStatus, Error: new(InvalidUsage, "Invalid destination filter.")), UsageError);
        }

        var result = shortcuts ? Shortcuts(string.Join(' ', arguments).Trim()) : Destinations(arguments);
        return (new(requestId, "ok", Result: result), 0);
    }

    /// <summary>Formats direct Windows handoffs from the registered catalogue.</summary>
    /// <param name="arguments">Validated category and filter terms.</param>
    /// <returns>Tab-separated commands and titles.</returns>
    private static string Destinations(ReadOnlySpan<string> arguments)
    {
        const string PanelPrefix = "panel-";
        var category = Category(arguments);
        var query = string.Join(' ', category is null ? arguments : arguments[1..]).Trim();
        var result = new StringBuilder();
        var items = SystemControls.Items;
        for (var index = 0; index < items.Count; index++)
        {
            var item = items[index];
            var topic = DestinationTopic(item.Target);
            if (topic is null || (category is not null && topic != category) || !item.MatchesMetadata(query))
            {
                continue;
            }

            if (result.Length != 0)
            {
                _ = result.AppendLine();
            }

            var id = item.Id.AsSpan(topic == "panel" ? PanelPrefix.Length : 0);
            _ = result.Append(topic).Append(' ').Append(id).Append('\t').Append(item.Title);
        }

        return result.ToString();
    }

    /// <summary>Prints exact interactive previews without sending a command or a key.</summary>
    /// <param name="query">Title, identifier, target or chord.</param>
    /// <returns>Tab-separated preview, keyboard label and title.</returns>
    private static string Shortcuts(string query)
    {
        var result = new StringBuilder();
        var items = SystemControls.Items;
        for (var index = 0; index < items.Count; index++)
        {
            var item = items[index];
            if (!item.Target.StartsWith("key:", StringComparison.Ordinal) || !SystemControls.Matches(item, query))
            {
                continue;
            }

            if (result.Length != 0)
            {
                _ = result.AppendLine();
            }

            _ = result.Append("access ").Append(SystemControls.PreviewPrefix).Append(item.Id).Append('\t')
                .Append(SystemControls.Shortcut(item.Id) ?? "Media key").Append('\t').Append(item.Title);
        }

        return result.ToString();
    }

    /// <summary>Recognizes a leading handoff category using the shared wire vocabulary.</summary>
    /// <param name="arguments">Optional search terms.</param>
    /// <returns>The exact category, or null to search all destinations.</returns>
    private static string? Category(ReadOnlySpan<string> arguments)
    {
        if (arguments.IsEmpty)
        {
            return null;
        }

        var name = arguments[0].ToLowerInvariant();
        return CommandTopics.TryParse(name, out var topic) && CommandTopics.IsDestination(topic) ? name : null;
    }

    /// <summary>Maps approved catalogue schemes to direct handoff commands.</summary>
    /// <param name="target">Registered control target.</param>
    /// <returns>The command name, or null for interactive controls.</returns>
    private static string? DestinationTopic(string target) => target.AsSpan(0, target.IndexOf(':')) switch
    {
        "shell" => "folder",
        "panel" => "panel",
        "native" => "tool",
        "ms-settings" => "settings-page",
        _ => null,
    };

    /// <summary>Checks local help aliases.</summary>
    /// <param name="command">The requested topic.</param>
    /// <returns>Whether the command requests usage instructions.</returns>
    private static bool IsHelp(string command) => command is "help" or "--help" or "-h";

    /// <summary>Checks argument-free local topics.</summary>
    /// <param name="command">The requested topic.</param>
    /// <returns>Whether the command rejects all extra arguments.</returns>
    private static bool IsArgumentFreeTopic(string command) => IsHelp(command) || command is "version" or "--version";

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
