// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;

namespace VeyloraRx.Ipc;

/// <summary>Parses and validates the shared command vocabulary before dispatch.</summary>
public static class CommandTopics
{
    /// <summary>Argument count accepted by the local pipe envelope.</summary>
    internal const int MaximumArguments = 128;

    /// <summary>Wire name for folder handoffs.</summary>
    private const string FolderName = "folder";

    /// <summary>Wire name for Control Panel handoffs.</summary>
    private const string PanelName = "panel";

    /// <summary>Wire name for direct Windows Settings handoffs.</summary>
    private const string SettingsPageName = "settings-page";

    /// <summary>Command for a registered native Windows utility.</summary>
    private const string ToolName = "tool";

    /// <summary>Maximum joined command text length.</summary>
    private const int MaximumInputLength = 1024;

    /// <summary>Limits destination IDs to lower-case letters and hyphens.</summary>
    private static readonly System.Buffers.SearchValues<char> DestinationCharacters = System.Buffers.SearchValues.Create("abcdefghijklmnopqrstuvwxyz-");

    /// <summary>Builds ordinal typed lookup once for both processes.</summary>
    private static readonly FrozenDictionary<string, CommandTopic> TopicsByName;

    /// <summary>Initializes the lookup and the client help in catalogue order.</summary>
    static CommandTopics()
    {
        var commands = new Dictionary<string, CommandTopic>(StringComparer.Ordinal)
        {
            ["status"] = CommandTopic.Status,
            ["stop"] = CommandTopic.Stop,
            ["settings"] = CommandTopic.Settings,
            ["theme"] = CommandTopic.Theme,
            ["dock"] = CommandTopic.Dock,
            ["controls"] = CommandTopic.Controls,
            ["keys"] = CommandTopic.Keys,
            ["run"] = CommandTopic.Run,
            ["search"] = CommandTopic.Search,
            ["notify"] = CommandTopic.Notify,
            ["notifications"] = CommandTopic.Notifications,
            ["timer"] = CommandTopic.Timer,
            ["todo"] = CommandTopic.Todo,
            ["event"] = CommandTopic.Event,
            ["switch"] = CommandTopic.Switch,
            ["windows"] = CommandTopic.Windows,
            ["apps"] = CommandTopic.Apps,
            ["power"] = CommandTopic.Power,
            ["reveal"] = CommandTopic.Reveal,
            ["resume"] = CommandTopic.Resume,
            ["restore"] = CommandTopic.Restore,
            ["diagnose"] = CommandTopic.Diagnose,
            ["quit"] = CommandTopic.Quit,
            ["layout"] = CommandTopic.Layout,
            ["displays"] = CommandTopic.Displays,
            ["layouts"] = CommandTopic.Layouts,
            ["clipboard"] = CommandTopic.Clipboard,
            ["shelf"] = CommandTopic.Shelf,
            ["calendar"] = CommandTopic.Calendar,
            ["help-panel"] = CommandTopic.HelpPanel,
            ["access"] = CommandTopic.Access,
            [FolderName] = CommandTopic.Folder,
            ["files"] = CommandTopic.Files,
            ["performance"] = CommandTopic.Performance,
            ["plans"] = CommandTopic.Plans,
            ["pins"] = CommandTopic.Pins,
            [PanelName] = CommandTopic.Panel,
            [SettingsPageName] = CommandTopic.SettingsPage,
            [ToolName] = CommandTopic.Tool,
        };
        Topics = string.Join(' ', commands.Keys);
        TopicsByName = commands.ToFrozenDictionary(StringComparer.Ordinal);
    }

    /// <summary>Gets the accepted topic names in help order.</summary>
    public static string Topics { get; }

    /// <summary>Parses an exact ordinal wire topic without allocating.</summary>
    /// <param name="command">The wire topic.</param>
    /// <param name="topic">The typed topic, or unknown.</param>
    /// <returns>Whether the topic is supported.</returns>
    public static bool TryParse(string? command, out CommandTopic topic)
    {
        topic = TopicsByName.GetValueOrDefault(command ?? string.Empty);
        return topic != CommandTopic.Unknown;
    }

    /// <summary>Rejects unsupported argument combinations before any command has effects.</summary>
    /// <param name="topic">The parsed topic.</param>
    /// <param name="arguments">The original arguments.</param>
    /// <returns>Whether arguments fit the command contract.</returns>
    public static bool Validate(CommandTopic topic, ReadOnlySpan<string> arguments)
    {
        if (topic is <= CommandTopic.Unknown or > CommandTopic.Tool)
        {
            return false;
        }

        if (IsDestination(topic))
        {
            return IsDestinationIdentifier(topic, arguments);
        }

        return arguments.IsEmpty ? topic != CommandTopic.Notify : ValidateArguments(topic, arguments);
    }

    /// <summary>Checks the wire names of requests handed off to Windows.</summary>
    /// <param name="name">Original request name.</param>
    /// <returns>Whether success reports a handoff to Windows.</returns>
    public static bool IsWindowsHandoff(string name) => name is FolderName or PanelName or SettingsPageName or ToolName;

    /// <summary>Identifies topics that require exactly one registered destination.</summary>
    /// <param name="topic">Validated wire topic.</param>
    /// <returns>Whether the host should dispatch by identifier.</returns>
    public static bool IsDestination(CommandTopic topic) => topic is CommandTopic.Folder or CommandTopic.Panel or CommandTopic.SettingsPage or CommandTopic.Tool;

    /// <summary>Checks arguments for a known topic with a nonempty argument list.</summary>
    /// <param name="topic">The parsed topic.</param>
    /// <param name="arguments">The original arguments.</param>
    /// <returns>Whether the arguments match.</returns>
    private static bool ValidateArguments(CommandTopic topic, ReadOnlySpan<string> arguments) => topic switch
    {
        CommandTopic.Files => arguments is ["window"],
        CommandTopic.Theme or CommandTopic.Layout or CommandTopic.Displays => IsPreference(arguments),
        _ => AcceptsText(topic) && IsText(arguments),
    };

    /// <summary>Identifies commands with free text arguments.</summary>
    /// <param name="topic">Typed wire command.</param>
    /// <returns>Whether the bounded text validator applies.</returns>
    private static bool AcceptsText(CommandTopic topic) => topic is CommandTopic.Keys or CommandTopic.Search or CommandTopic.Run
        or CommandTopic.Access or CommandTopic.Timer or CommandTopic.Todo or CommandTopic.Event or CommandTopic.Notify;

    /// <summary>Checks the identifier syntax before the host checks the registered destination catalogue.</summary>
    /// <param name="topic">Destination catalogue.</param>
    /// <param name="arguments">The original arguments.</param>
    /// <returns>Whether one short lower-case identifier was supplied.</returns>
    private static bool IsDestinationIdentifier(CommandTopic topic, ReadOnlySpan<string> arguments)
    {
        const int MaximumLength = 32;
        const int MaximumPageLength = 48;
        return arguments is [{ Length: > 0 } id]
            && id.Length <= (topic == CommandTopic.SettingsPage ? MaximumPageLength : MaximumLength)
            && id[0] != '-'
            && id[^1] != '-'
            && !id.AsSpan().ContainsAnyExcept(DestinationCharacters)
            && !id.Contains("--", StringComparison.Ordinal);
    }

    /// <summary>Checks one bounded preference without interpreting its value.</summary>
    /// <param name="arguments">The original arguments.</param>
    /// <returns>Whether one value was supplied.</returns>
    private static bool IsPreference(ReadOnlySpan<string> arguments) =>
        arguments.Length == 1 && IsText(arguments);

    /// <summary>Checks the aggregate text before allocating a joined string.</summary>
    /// <param name="arguments">The original arguments.</param>
    /// <returns>Whether the joined text fits the shell input.</returns>
    private static bool IsText(ReadOnlySpan<string> arguments)
    {
        if (arguments.Length > MaximumArguments)
        {
            return false;
        }

        var hasText = false;
        var length = arguments.Length - 1;
        foreach (var argument in arguments)
        {
            if (argument is null)
            {
                return false;
            }

            length += argument.Length;
            if (length > MaximumInputLength || argument.AsSpan().ContainsAny('\0', '\r', '\n'))
            {
                return false;
            }

            hasText = hasText || !argument.AsSpan().IsWhiteSpace();
        }

        return hasText;
    }
}
