// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text.Json;
using VeyloraRx.Controls;
using VeyloraRx.Ipc;
using Client = VeyloraRxCtl.Program;

namespace VeyloraRx.Tests;

/// <summary>Checks local discovery against the destinations the host accepts.</summary>
public sealed class DestinationDiscoveryTests
{
    /// <summary>Local catalogue command.</summary>
    private const string Command = "destinations";

    /// <summary>Structured output switch.</summary>
    private const string JsonFlag = "--json";

    /// <summary>Checks the complete catalogue, short panel identifiers and wire syntax.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task ListsEveryHostDestination()
    {
        var (exit, output) = await RunAsync(Command);
        await Assert.That(exit).IsEqualTo(0);
        await Assert.That(output.EndsWith(Environment.NewLine, StringComparison.Ordinal)).IsTrue();
        var result = output[..^Environment.NewLine.Length];
        await Assert.That(result.EndsWith('\n')).IsFalse();
        var lines = result.Split(Environment.NewLine);
        var expected = new List<string>();
        foreach (var item in SystemControls.Items)
        {
            if (WindowsShortcuts.Folders.ContainsKey(item.Id))
            {
                expected.Add($"folder {item.Id}\t{item.Title}");
            }

            if (WindowsShortcuts.Tools.ContainsKey(item.Id))
            {
                expected.Add($"tool {item.Id}\t{item.Title}");
            }

            if (SystemControls.IsSettingsPage(item.Id))
            {
                expected.Add($"settings-page {item.Id}\t{item.Title}");
            }
        }

        foreach (var (id, controlId) in WindowsShortcuts.Panels)
        {
            foreach (var item in SystemControls.Items)
            {
                if (item.Id == controlId)
                {
                    expected.Add($"panel {id}\t{item.Title}");
                }
            }
        }

        Array.Sort(lines, StringComparer.Ordinal);
        expected.Sort(StringComparer.Ordinal);
        await Assert.That(string.Join(Environment.NewLine, lines)).IsEqualTo(string.Join(Environment.NewLine, expected));
        foreach (var line in lines)
        {
            var separator = line.IndexOf(' ');
            var tab = line.IndexOf('\t');
            await Assert.That(separator > 0 && tab > separator + 1 && tab < line.Length - 1).IsTrue();
            var topicName = line[..separator];
            var id = line[(separator + 1)..tab];
            await Assert.That(CommandTopics.TryParse(topicName, out var topic)).IsTrue();
            await Assert.That(CommandTopics.Validate(topic, [id])).IsTrue();
        }
    }

    /// <summary>Filters by a case-insensitive multiword title and by a topic name.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task FiltersDestinations()
    {
        var (titleExit, titleOutput) = await RunAsync(Command, "fIlE", "eXpLoReR", "oPtIoNs");
        await Assert.That(titleExit).IsEqualTo(0);
        await Assert.That(titleOutput).IsEqualTo($"panel folder-options\tFile Explorer Options{Environment.NewLine}");

        var (_, allOutput) = await RunAsync(Command);
        var all = allOutput[..^Environment.NewLine.Length].Split(Environment.NewLine);
        foreach (var topic in new[] { "folder", "panel", "settings-page", "tool" })
        {
            var expected = new List<string>();
            foreach (var line in all)
            {
                if (line.StartsWith($"{topic} ", StringComparison.Ordinal))
                {
                    expected.Add(line);
                }
            }

            var (topicExit, topicOutput) = await RunAsync(Command, topic.ToUpperInvariant());
            await Assert.That(topicExit).IsEqualTo(0);
            await Assert.That(topicOutput[..^Environment.NewLine.Length]).IsEqualTo(string.Join(Environment.NewLine, expected));
        }

        var (_, settings) = await RunAsync(Command, "settings");
        await Assert.That(settings).Contains("settings-page settings");
        var (narrowExit, narrowOutput) = await RunAsync(Command, "panel", "folder");
        await Assert.That(narrowExit).IsEqualTo(0);
        await Assert.That(narrowOutput).IsEqualTo($"panel folder-options\tFile Explorer Options{Environment.NewLine}");

        var (emptyExit, emptyOutput) = await RunAsync(Command, "no-such-destination-xyz");
        await Assert.That(emptyExit).IsEqualTo(0);
        await Assert.That(emptyOutput).IsEqualTo(Environment.NewLine);
    }

    /// <summary>Returns the same local result inside the standard JSON response envelope.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task JsonUsesResponseEnvelope()
    {
        var (_, text) = await RunAsync(Command, "file", "explorer", "options");
        var (exit, json) = await RunAsync(Command, "file", "explorer", "options", JsonFlag);
        await Assert.That(exit).IsEqualTo(0);
        using var document = JsonDocument.Parse(json);
        await Assert.That(document.RootElement.GetProperty("status").GetString()).IsEqualTo("ok");
        await Assert.That(document.RootElement.GetProperty("result").GetString()).IsEqualTo(text[..^Environment.NewLine.Length]);

        var (emptyExit, emptyJson) = await RunAsync(Command, "no-such-destination-xyz", JsonFlag);
        await Assert.That(emptyExit).IsEqualTo(0);
        using var empty = JsonDocument.Parse(emptyJson);
        await Assert.That(empty.RootElement.GetProperty("result").GetString()).IsEqualTo(string.Empty);
    }

    /// <summary>Rejects unsafe or oversized search text before contacting transport.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task RejectsInvalidSearchText()
    {
        const int MaximumLength = 1024;
        const int UsageError = 2;
        foreach (var value in new[] { "bad\nvalue", "bad\rvalue", "bad\0value", new string('x', MaximumLength + 1) })
        {
            var (exit, json) = await RunAsync(Command, value, JsonFlag);
            await Assert.That(exit).IsEqualTo(UsageError);
            using var document = JsonDocument.Parse(json);
            await Assert.That(document.RootElement.GetProperty("error").GetProperty("code").GetString()).IsEqualTo("invalid_usage");
        }

        var (boundaryExit, boundaryOutput) = await RunAsync(Command, new string('x', MaximumLength));
        await Assert.That(boundaryExit).IsEqualTo(0);
        await Assert.That(boundaryOutput).IsEqualTo(Environment.NewLine);
        var (joinedExit, _) = await RunAsync(Command, new string('x', MaximumLength), "x");
        await Assert.That(joinedExit).IsEqualTo(UsageError);
    }

    /// <summary>Runs discovery with a transport that must never be called.</summary>
    /// <param name="args">Command arguments.</param>
    /// <returns>The exit status and output.</returns>
    private static async Task<(int Exit, string Output)> RunAsync(params string[] args)
    {
        await using var output = new StringWriter(CultureInfo.InvariantCulture);
        var exit = await Client.ExecuteAsync(args, output, static (_, _) => throw new InvalidOperationException("Discovery must remain local."));
        return (exit, output.ToString());
    }
}
