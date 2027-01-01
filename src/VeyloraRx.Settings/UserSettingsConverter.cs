// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace VeyloraRx.Settings;

/// <summary>Explicit, reflection-free settings JSON contract.</summary>
[System.Diagnostics.DebuggerDisplay("User settings converter")]
internal sealed class UserSettingsConverter : JsonConverter<UserSettings>
{
    /// <inheritdoc/>
    /// <exception cref="JsonException">A field has an incompatible JSON type or numeric range.</exception>
    public override UserSettings Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        using var document = JsonDocument.ParseValue(ref reader);
        try
        {
            var settings = new UserSettings();
            foreach (var property in document.RootElement.EnumerateObject())
            {
                settings = Apply(settings, property);
            }

            return settings;
        }
        catch (InvalidOperationException error)
        {
            throw new JsonException("settings: a field has an incompatible JSON type.", error);
        }
        catch (FormatException error)
        {
            throw new JsonException("schemaVersion: expected a 32-bit integer.", error);
        }
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, UserSettings value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        writer.WriteNumber("schemaVersion", value.SchemaVersion);
        writer.WriteBoolean("takeover", value.Takeover);
        writer.WriteString("theme", value.Theme);
        writer.WriteString("layout", value.Layout);
        writer.WriteString("displays", value.Displays);
        writer.WriteStartArray("pins");
        foreach (var pin in value.Pins)
        {
            writer.WriteStringValue(pin);
        }

        writer.WriteEndArray();
        writer.WriteBoolean("clipboardHistory", value.ClipboardHistory);
        writer.WriteBoolean("persistDriveCache", value.PersistDriveCache);
        writer.WriteString("dockEdge", value.DockEdge);
        writer.WriteBoolean("showClock", value.ShowClock);
        writer.WriteBoolean("dockReserve", value.DockReserve);
        writer.WriteBoolean("dockAutoHide", value.DockAutoHide);
        writer.WriteBoolean("windowsLeftAligned", value.WindowsLeftAligned);
        writer.WriteString("windowsSearch", value.WindowsSearch);
        writer.WriteString("barEdge", value.BarEdge);
        writer.WriteString("revealShortcut", value.RevealShortcut);
        writer.WriteBoolean("windowsIndex", value.WindowsIndex);
        writer.WriteBoolean("notificationAccess", value.NotificationAccess);
        writer.WriteBoolean("automaticUpdates", value.AutomaticUpdates);
        writer.WriteEndObject();
    }

    /// <summary>Applies scalar and layout fields.</summary>
    /// <param name="settings">Existing settings.</param>
    /// <param name="property">JSON property.</param>
    /// <returns>Updated settings.</returns>
    private static UserSettings Apply(UserSettings settings, JsonProperty property)
    {
        if (property.NameEquals("schemaVersion"))
        {
            return settings with { SchemaVersion = property.Value.GetInt32() };
        }

        if (property.NameEquals("takeover"))
        {
            return settings with { Takeover = property.Value.GetBoolean() };
        }

        if (property.NameEquals("theme"))
        {
            return settings with { Theme = property.Value.GetString()! };
        }

        if (property.NameEquals("layout"))
        {
            return settings with { Layout = property.Value.GetString()! };
        }

        if (property.NameEquals("displays"))
        {
            return settings with { Displays = property.Value.GetString()! };
        }

        if (property.NameEquals("pins"))
        {
            return settings with { Pins = ReadPins(property.Value) };
        }

        if (property.NameEquals("clipboardHistory"))
        {
            return settings with { ClipboardHistory = property.Value.GetBoolean() };
        }

        return property.NameEquals("dockEdge")
            ? settings with { DockEdge = property.Value.GetString()! }
            : ApplyOther(settings, property);
    }

    /// <summary>Applies remaining fields and ignores unknown extensions.</summary>
    /// <param name="settings">Existing settings.</param>
    /// <param name="property">JSON property.</param>
    /// <returns>Updated settings.</returns>
    private static UserSettings ApplyOther(UserSettings settings, JsonProperty property)
    {
        if (property.NameEquals("windowsSearch"))
        {
            return settings with { WindowsSearch = property.Value.GetString()! };
        }

        if (property.NameEquals("windowsLeftAligned"))
        {
            return settings with { WindowsLeftAligned = property.Value.GetBoolean() };
        }

        if (property.NameEquals("persistDriveCache"))
        {
            return settings with { PersistDriveCache = property.Value.GetBoolean() };
        }

        if (property.NameEquals("showClock"))
        {
            return settings with { ShowClock = property.Value.GetBoolean() };
        }

        if (property.NameEquals("dockReserve"))
        {
            return settings with { DockReserve = property.Value.GetBoolean() };
        }

        return property.NameEquals("dockAutoHide")
            ? settings with { DockAutoHide = property.Value.GetBoolean() }
            : ApplyBar(settings, property);
    }

    /// <summary>Reads bar and session options.</summary>
    /// <param name="settings">Current settings.</param>
    /// <param name="property">JSON field.</param>
    /// <returns>Updated settings.</returns>
    private static UserSettings ApplyBar(UserSettings settings, JsonProperty property)
    {
        if (property.NameEquals("barEdge"))
        {
            return settings with { BarEdge = property.Value.GetString()! };
        }

        if (property.NameEquals("revealShortcut"))
        {
            return settings with { RevealShortcut = property.Value.GetString()! };
        }

        if (property.NameEquals("windowsIndex"))
        {
            return settings with { WindowsIndex = property.Value.GetBoolean() };
        }

        if (property.NameEquals("notificationAccess"))
        {
            return settings with { NotificationAccess = property.Value.GetBoolean() };
        }

        return property.NameEquals("automaticUpdates")
            ? settings with { AutomaticUpdates = property.Value.GetBoolean() }
            : settings;
    }

    /// <summary>Reads pinned identities including null for shared validator rejection.</summary>
    /// <param name="value">JSON pins array.</param>
    /// <returns>The pinned identities.</returns>
    private static string[] ReadPins(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Null)
        {
            return null!;
        }

        var pins = new List<string>(value.GetArrayLength());
        foreach (var pin in value.EnumerateArray())
        {
            pins.Add(pin.GetString()!);
        }

        return [.. pins];
    }
}
