// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Text.Json;
using System.Text.Json.Serialization;

namespace VeyloraRx.Search;

/// <summary>Encodes cache rows directly without reflection or generated serializer machinery.</summary>
internal sealed class DriveCacheCodec : JsonConverter<DriveCacheRow[]>
{
    /// <summary>Reads the compact root, format and ordered page array for each row.</summary>
    /// <param name="reader">Verified database payload reader.</param>
    /// <param name="typeToConvert">The row array type.</param>
    /// <param name="options">Registered contract options.</param>
    /// <returns>Reconstructed independent cache rows.</returns>
    /// <exception cref="JsonException">A row has an invalid shape or missing root.</exception>
    public override DriveCacheRow[] Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        Require(reader.TokenType, JsonTokenType.StartArray);
        var rows = new List<DriveCacheRow>();
        while (Next(ref reader) != JsonTokenType.EndArray)
        {
            Require(reader.TokenType, JsonTokenType.StartArray);
            Require(Next(ref reader), JsonTokenType.String);
            var root = reader.GetString()!;
            Require(Next(ref reader), JsonTokenType.Number);
            if (!reader.TryGetInt32(out var version))
            {
                throw new JsonException("Invalid drive cache format version.");
            }

            Require(Next(ref reader), JsonTokenType.StartArray);
            var pages = new List<byte[]>();
            while (Next(ref reader) != JsonTokenType.EndArray)
            {
                Require(reader.TokenType, JsonTokenType.String);
                if (!reader.TryGetBytesFromBase64(out var page))
                {
                    throw new JsonException("Invalid drive cache page.");
                }

                pages.Add(page);
            }

            Require(Next(ref reader), JsonTokenType.EndArray);
            rows.Add(new(root, version, [.. pages]));
        }

        return [.. rows];
    }

    /// <summary>Writes immutable cache rows using native JSON primitives.</summary>
    /// <param name="writer">Database checkpoint or journal writer.</param>
    /// <param name="value">Complete row set.</param>
    /// <param name="options">Registered contract options.</param>
    public override void Write(Utf8JsonWriter writer, DriveCacheRow[] value, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        foreach (var row in value)
        {
            writer.WriteStartArray();
            writer.WriteStringValue(row.Root);
            writer.WriteNumberValue(row.FormatVersion);
            writer.WriteStartArray();
            foreach (var page in row.Pages)
            {
                writer.WriteBase64StringValue(page);
            }

            writer.WriteEndArray();
            writer.WriteEndArray();
        }

        writer.WriteEndArray();
    }

    /// <summary>Reads the next element of a complete cache payload.</summary>
    /// <param name="reader">Current entry.</param>
    /// <returns>Type of the next token.</returns>
    /// <exception cref="JsonException">The input ended prematurely.</exception>
    private static JsonTokenType Next(ref Utf8JsonReader reader) =>
        reader.Read() ? reader.TokenType : throw new JsonException("Incomplete drive cache.");

    /// <summary>Checks the expected structure before decoding a value.</summary>
    /// <param name="actual">Token in the input.</param>
    /// <param name="expected">Required token.</param>
    /// <exception cref="JsonException">The input does not match the cache schema.</exception>
    private static void Require(JsonTokenType actual, JsonTokenType expected)
    {
        if (actual != expected)
        {
            throw new JsonException("Invalid drive cache row.");
        }
    }
}
