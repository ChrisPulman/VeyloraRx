// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Ipc.Tests;

/// <summary>Checks the shared command contract without invoking desktop actions.</summary>
public sealed class CommandTopicTests
{
    /// <summary>Parses the full vocabulary and rejects unknown names.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task ParsesTopics()
    {
        var topics = CommandTopics.Topics.Split(' ');
        var known = Enum.GetValues<CommandTopic>();
        await Assert.That(topics.Length).IsEqualTo(known.Length - 1);
        var index = 1;
        foreach (var name in topics)
        {
            await Assert.That(CommandTopics.TryParse(name, out var topic)).IsTrue();
            await Assert.That(topic).IsEqualTo(known[index]);
            await Assert.That(CommandTopics.IsWindowsHandoff(name)).IsEqualTo(CommandTopics.IsDestination(topic));
            index++;
            var optional = topic is not (CommandTopic.Notify or CommandTopic.Folder or CommandTopic.Panel or CommandTopic.SettingsPage or CommandTopic.Tool);
            await Assert.That(CommandTopics.Validate(topic, [])).IsEqualTo(optional);
        }

        await Assert.That(CommandTopics.TryParse(null, out var missing)).IsFalse();
        await Assert.That(missing).IsEqualTo(CommandTopic.Unknown);
        await Assert.That(CommandTopics.TryParse("STATUS", out _)).IsFalse();
        await Assert.That(CommandTopics.TryParse(string.Empty, out _)).IsFalse();
        await Assert.That(CommandTopics.Validate(CommandTopic.Unknown, [])).IsFalse();
        await Assert.That(CommandTopics.Validate((CommandTopic)(-1), [])).IsFalse();
        await Assert.That(CommandTopics.Validate((CommandTopic)int.MaxValue, [])).IsFalse();
    }

    /// <summary>Accepts the two browser modes and rejects extra paths or flags.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task ExplorerModes()
    {
        await Assert.That(CommandTopics.Validate(CommandTopic.Files, [])).IsTrue();
        await Assert.That(CommandTopics.Validate(CommandTopic.Files, ["window"])).IsTrue();
        await Assert.That(CommandTopics.Validate(CommandTopic.Files, ["window", @"C:\"])).IsFalse();
        await Assert.That(CommandTopics.Validate(CommandTopic.Files, ["Window"])).IsFalse();
    }

    /// <summary>Prevents arguments from changing UI-only commands.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task RejectsUnexpectedArguments()
    {
        foreach (var topic in new[]
        {
            CommandTopic.Performance, CommandTopic.Plans, CommandTopic.Pins,
            CommandTopic.Status, CommandTopic.Stop, CommandTopic.Settings, CommandTopic.Windows, CommandTopic.Layouts,
            CommandTopic.Files, CommandTopic.Clipboard, CommandTopic.Shelf, CommandTopic.Calendar, CommandTopic.HelpPanel, CommandTopic.Switch, CommandTopic.Power,
        })
        {
            await Assert.That(CommandTopics.Validate(topic, ["unexpected"])).IsFalse();
        }
    }

    /// <summary>Preserves preference validation in the host while checking arity and size.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task ChecksPreferences()
    {
        const int MaximumInputLength = 1024;
        foreach (var topic in new[] { CommandTopic.Theme, CommandTopic.Layout, CommandTopic.Displays })
        {
            await Assert.That(CommandTopics.Validate(topic, ["value"])).IsTrue();
            await Assert.That(CommandTopics.Validate(topic, ["value\r"])).IsFalse();
            await Assert.That(CommandTopics.Validate(topic, ["\nvalue"])).IsFalse();
            await Assert.That(CommandTopics.Validate(topic, ["a\0b"])).IsFalse();
            await Assert.That(CommandTopics.Validate(topic, ["value", "extra"])).IsFalse();
        }

        await Assert.That(CommandTopics.Validate(CommandTopic.Theme, [" "])).IsFalse();
        await Assert.That(CommandTopics.Validate(CommandTopic.Theme, [null!])).IsFalse();
        await Assert.That(CommandTopics.Validate(CommandTopic.Theme, [new string('x', MaximumInputLength)])).IsTrue();
        await Assert.That(CommandTopics.Validate(CommandTopic.Theme, [new string('x', MaximumInputLength + 1)])).IsFalse();
    }

    /// <summary>Checks the pipe argument limit independently of the joined text length.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task ChecksArgumentCount()
    {
        const int Limit = 128;
        var words = new string[Limit + 1];
        Array.Fill(words, "x");
        await Assert.That(CommandTopics.Validate(CommandTopic.Notify, words.AsSpan(0, Limit))).IsTrue();
        await Assert.That(CommandTopics.Validate(CommandTopic.Notify, words)).IsFalse();

        const int Iterations = 1024;
        var accepted = 0;
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var index = 0; index < Iterations; index++)
        {
            if (CommandTopics.Validate(CommandTopic.Notify, words.AsSpan(0, Limit)))
            {
                accepted++;
            }
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        await Assert.That(accepted).IsEqualTo(Iterations);
        await Assert.That(allocated).IsEqualTo(0L);
    }

    /// <summary>Checks aggregate text bounds including separators before allocation.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task ChecksText()
    {
        const int MaximumInputLength = 1024;
        foreach (var topic in new[] { CommandTopic.Keys, CommandTopic.Search, CommandTopic.Run, CommandTopic.Access, CommandTopic.Timer, CommandTopic.Todo, CommandTopic.Event, CommandTopic.Notify })
        {
            await Assert.That(CommandTopics.Validate(topic, ["sample", "query"])).IsTrue();
            await Assert.That(CommandTopics.Validate(topic, [string.Empty, "\t", " "])).IsFalse();
            await Assert.That(CommandTopics.Validate(topic, [string.Empty, "query", " "])).IsTrue();
        }

        await Assert.That(CommandTopics.Validate(CommandTopic.Search, [new string('x', MaximumInputLength)])).IsTrue();
        await Assert.That(CommandTopics.Validate(CommandTopic.Search, [new string('x', MaximumInputLength), string.Empty])).IsFalse();
        await Assert.That(CommandTopics.Validate(CommandTopic.Search, [string.Empty])).IsFalse();
        await Assert.That(CommandTopics.Validate(CommandTopic.Search, [null!])).IsFalse();
        await Assert.That(CommandTopics.Validate(CommandTopic.Search, ["a\0b"])).IsFalse();
        await Assert.That(CommandTopics.Validate(CommandTopic.Search, ["a\rb"])).IsFalse();
        await Assert.That(CommandTopics.Validate(CommandTopic.Search, ["a\nb"])).IsFalse();
    }

    /// <summary>Checks that destination requests cannot contain paths, switches or URI text.</summary>
    /// <param name="topic">Destination type.</param>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    [Arguments(CommandTopic.Folder)]
    [Arguments(CommandTopic.Panel)]
    [Arguments(CommandTopic.SettingsPage)]
    [Arguments(CommandTopic.Tool)]
    public async Task AcceptsOnlyOneDestinationIdentifier(CommandTopic topic)
    {
        const int MaximumDestination = 32;
        const int MaximumPage = 48;
        var maximum = topic == CommandTopic.SettingsPage ? MaximumPage : MaximumDestination;
        await Assert.That(CommandTopics.Validate(topic, [new string('a', maximum)])).IsTrue();
        await Assert.That(CommandTopics.Validate(topic, ["this-pc"])).IsTrue();
        await Assert.That(CommandTopics.Validate(topic, ["documents", "downloads"])).IsFalse();
        await Assert.That(CommandTopics.Validate(topic, [null!])).IsFalse();
        await Assert.That(CommandTopics.Validate(topic, [string.Empty])).IsFalse();
        await Assert.That(CommandTopics.Validate(topic, [new string('a', maximum + 1)])).IsFalse();
        await Assert.That(CommandTopics.Validate(topic, ["--help"])).IsFalse();
        await Assert.That(CommandTopics.Validate(topic, ["-h"])).IsFalse();
        await Assert.That(CommandTopics.Validate(topic, ["taskbar-"])).IsFalse();
        await Assert.That(CommandTopics.Validate(topic, ["event--viewer"])).IsFalse();
        await Assert.That(CommandTopics.Validate(topic, ["shell:Desktop"])).IsFalse();
        await Assert.That(CommandTopics.Validate(topic, [@"C:\"])).IsFalse();
    }
}
