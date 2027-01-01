// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace VeyloraRx.Settings.Tests;

/// <summary>Checks the independent Windows-style taskbar preference.</summary>
public sealed class WindowsAlignmentTests
{
    /// <summary>Checks legacy defaults, supported values and invalid input.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task WindowsSearchJson()
    {
        var context = new SettingsJsonContext();
        await Assert.That(JsonSerializer.Deserialize("{}", context.UserSettings)!.WindowsSearch).IsEqualTo("Box");
        foreach (var mode in new[] { "Box", "Label", "Icon", "Hidden" })
        {
            var settings = new UserSettings { WindowsSearch = mode };
            SettingsValidator.Validate(settings);
            var json = JsonSerializer.Serialize(settings, context.UserSettings);
            await Assert.That(JsonSerializer.Deserialize(json, context.UserSettings)!.WindowsSearch).IsEqualTo(mode);
        }

        await Assert.That(static () => SettingsValidator.Validate(new UserSettings { WindowsSearch = "unknown" })).Throws<ArgumentException>();
        await Assert.That(() => JsonSerializer.Deserialize("{\"windowsSearch\":true}", context.UserSettings)).Throws<JsonException>();
    }

    /// <summary>Missing preferences retain centred alignment and both explicit values round trip.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task AlignmentJson()
    {
        var context = new SettingsJsonContext();
        await Assert.That(JsonSerializer.Deserialize("{}", context.UserSettings)!.WindowsLeftAligned).IsFalse();
        foreach (var left in new[] { false, true })
        {
            var settings = new UserSettings { WindowsLeftAligned = left };
            var json = JsonSerializer.Serialize(settings, context.UserSettings);
            await Assert.That(JsonSerializer.Deserialize(json, context.UserSettings)!.WindowsLeftAligned).IsEqualTo(left);
        }

        await Assert.That(() => JsonSerializer.Deserialize("{\"windowsLeftAligned\":\"left\"}", context.UserSettings)).Throws<JsonException>();
    }
}
