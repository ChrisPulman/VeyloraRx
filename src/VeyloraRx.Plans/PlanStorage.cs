// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace VeyloraRx.Plans;

/// <summary>Reads and writes the original JSON schema without reflection or generated code.</summary>
internal static class PlanStorage
{
    /// <summary>Reads a persisted collection.</summary>
    /// <param name="path">The storage path.</param>
    /// <returns>The saved items.</returns>
    internal static List<PlanEntry> Read(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(path));
        var entries = new List<PlanEntry>();
        if (document.RootElement.ValueKind == JsonValueKind.Null)
        {
            return entries;
        }

        foreach (var element in document.RootElement.EnumerateArray())
        {
            entries.Add(ReadEntry(element));
        }

        return entries;
    }

    /// <summary>Writes a collection directly to a UTF-8 stream.</summary>
    /// <param name="path">The destination path.</param>
    /// <param name="entries">The saved items.</param>
    internal static void Write(string path, List<PlanEntry> entries)
    {
        using var stream = File.Create(path);
        using var writer = new Utf8JsonWriter(stream);
        writer.WriteStartArray();
        foreach (var entry in entries)
        {
            writer.WriteStartObject();
            writer.WriteString(nameof(entry.Id), entry.Id);
            writer.WriteString(nameof(entry.Title), entry.Title);
            writer.WriteNumber(nameof(entry.Kind), (int)entry.Kind);
            writer.WriteBoolean(nameof(entry.IsCompleted), entry.IsCompleted);
            writer.WriteBoolean(nameof(entry.IsPaused), entry.IsPaused);
            writer.WriteNumber(nameof(entry.Recurrence), (int)entry.Recurrence);
            writer.WriteBoolean(nameof(entry.IsAllDay), entry.IsAllDay);
            writer.WriteNumber(nameof(entry.RecurrenceDay), entry.RecurrenceDay);
            if (entry.ZoneId is not null)
            {
                writer.WriteString(nameof(entry.ZoneId), entry.ZoneId);
            }

            if (entry.DueAt.HasValue)
            {
                writer.WriteString(nameof(entry.DueAt), entry.DueAt.Value);
            }
            else
            {
                writer.WriteNull(nameof(entry.DueAt));
            }

            writer.WriteString(nameof(entry.Duration), entry.Duration.ToString("c", CultureInfo.InvariantCulture));
            writer.WriteString(nameof(entry.PausedRemaining), entry.PausedRemaining.ToString("c", CultureInfo.InvariantCulture));
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.Flush();
        stream.Flush(true);
    }

    /// <summary>Reads one object, preserving defaults for absent properties.</summary>
    /// <param name="element">The saved object.</param>
    /// <returns>The saved item.</returns>
    private static PlanEntry ReadEntry(JsonElement element)
    {
        var entry = new PlanEntry();
        foreach (var property in element.EnumerateObject())
        {
            ReadProperty(entry, property);
        }

        return entry;
    }

    /// <summary>Reads a known property without allocating its name.</summary>
    /// <param name="entry">The item to populate.</param>
    /// <param name="property">The saved property.</param>
    private static void ReadProperty(PlanEntry entry, JsonProperty property)
    {
        if (property.NameEquals(nameof(entry.Id)))
        {
            entry.Id = property.Value.GetGuid();
            return;
        }

        if (property.NameEquals(nameof(entry.Title)))
        {
            entry.Title = property.Value.GetString() ?? string.Empty;
            return;
        }

        if (property.NameEquals(nameof(entry.Kind)))
        {
            entry.Kind = (PlanKind)property.Value.GetInt32();
            return;
        }

        if (property.NameEquals(nameof(entry.IsCompleted)))
        {
            entry.IsCompleted = property.Value.GetBoolean();
            return;
        }

        if (property.NameEquals(nameof(entry.IsPaused)))
        {
            entry.IsPaused = property.Value.GetBoolean();
            return;
        }

        if (property.NameEquals(nameof(entry.DueAt)))
        {
            entry.DueAt = ReadDueAt(property.Value);
            return;
        }

        if (property.NameEquals(nameof(entry.Duration)))
        {
            entry.Duration = ReadDuration(property.Value);
            return;
        }

        if (property.NameEquals(nameof(entry.PausedRemaining)))
        {
            entry.PausedRemaining = ReadDuration(property.Value);
            return;
        }

        ReadRecurrenceProperty(entry, property);
    }

    /// <summary>Reads optional calendar metadata.</summary>
    /// <param name="entry">The item.</param>
    /// <param name="property">The property.</param>
    /// <exception cref="JsonException">Calendar metadata is invalid.</exception>
    private static void ReadRecurrenceProperty(PlanEntry entry, JsonProperty property)
    {
        if (property.NameEquals(nameof(entry.ZoneId)))
        {
            entry.ZoneId = property.Value.GetString();
            return;
        }

        if (property.NameEquals(nameof(entry.Recurrence)))
        {
            entry.Recurrence = (PlanRecurrence)property.Value.GetInt32();
            if (!Enum.IsDefined(entry.Recurrence))
            {
                throw new JsonException("Unknown recurrence interval.");
            }

            return;
        }

        if (property.NameEquals(nameof(entry.IsAllDay)))
        {
            entry.IsAllDay = property.Value.GetBoolean();
            return;
        }

        if (!property.NameEquals(nameof(entry.RecurrenceDay)))
        {
            return;
        }

        entry.RecurrenceDay = property.Value.GetInt32();
        const int MaximumDay = 31;
        if (entry.RecurrenceDay < 0 || entry.RecurrenceDay > MaximumDay)
        {
            throw new JsonException("Invalid recurrence day.");
        }
    }

    /// <summary>Reads a nullable scheduled instant.</summary>
    /// <param name="element">The saved instant.</param>
    /// <returns>The parsed instant.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static DateTimeOffset? ReadDueAt(JsonElement element) => element.ValueKind == JsonValueKind.Null ? null : element.GetDateTimeOffset();

    /// <summary>Reads the invariant duration representation.</summary>
    /// <param name="element">The saved duration.</param>
    /// <returns>The parsed duration.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static TimeSpan ReadDuration(JsonElement element) => TimeSpan.ParseExact(element.GetString() ?? string.Empty, "c", CultureInfo.InvariantCulture);
}
