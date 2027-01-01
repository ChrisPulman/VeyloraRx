// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace VeyloraRx.Settings.Tests;

/// <summary>Checks the independent Windows-style taskbar preference.</summary>
public sealed class WindowsAlignmentTests
{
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
