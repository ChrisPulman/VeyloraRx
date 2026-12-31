// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Buffers;
using System.Buffers.Text;
using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace VeyloraRx.Search;

/// <summary>Encodes cache rows directly without reflection or generated serializer machinery.</summary>
internal sealed class DriveCacheCodec : JsonConverter<DriveCacheRow[]>
{
    /// <summary>Minimum page size worth compressing.</summary>
    private const int MinimumSize = 1024;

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
                pages.Add(ReadPage(ref reader));
            }

            var cursor = ReadCursor(ref reader);
            rows.Add(new(root, version, [.. pages]) { Cursor = cursor });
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
                WritePage(writer, page);
            }

            writer.WriteEndArray();
            if (row.Cursor is { } cursor)
            {
                writer.WriteStartArray();
                writer.WriteNumberValue(cursor.JournalId);
                writer.WriteNumberValue(cursor.Next);
                writer.WriteEndArray();
            }

            writer.WriteEndArray();
        }

        writer.WriteEndArray();
    }

    /// <summary>Reads a paired position or accepts a legacy row ending after the pages.</summary>
    /// <param name="reader">Reader positioned at the end of the page collection.</param>
    /// <returns>The complete checkpoint, if present.</returns>
    /// <exception cref="JsonException">The position is malformed.</exception>
    private static (long JournalId, long Next)? ReadCursor(ref Utf8JsonReader reader)
    {
        if (Next(ref reader) == JsonTokenType.EndArray)
        {
            return null;
        }

        Require(reader.TokenType, JsonTokenType.StartArray);
        Require(Next(ref reader), JsonTokenType.Number);
        if (!reader.TryGetInt64(out var id))
        {
            throw new JsonException("Invalid journal identifier.");
        }

        Require(Next(ref reader), JsonTokenType.Number);
        if (!reader.TryGetInt64(out var next) || next < 0)
        {
            throw new JsonException("Invalid journal offset.");
        }

        Require(Next(ref reader), JsonTokenType.EndArray);
        Require(Next(ref reader), JsonTokenType.EndArray);
        return (id, next);
    }

    /// <summary>Accepts raw pages and bounded compressed pages with an explicit decoded size.</summary>
    /// <param name="reader">Page value in the current row.</param>
    /// <returns>Original packed bytes.</returns>
    /// <exception cref="JsonException">Invalid database page data.</exception>
    private static byte[] ReadPage(ref Utf8JsonReader reader)
    {
        if (reader.TokenType == JsonTokenType.String)
        {
            return Decode(ref reader);
        }

        Require(reader.TokenType, JsonTokenType.StartArray);
        Require(Next(ref reader), JsonTokenType.Number);
        if (!reader.TryGetInt32(out var size) || size is < MinimumSize or > DrivePage.MaximumBytes)
        {
            throw new JsonException("Invalid decoded drive page size.");
        }

        Require(Next(ref reader), JsonTokenType.String);

        // CopyString handles both split JSON tokens and escaped Base64 characters.
        var length = checked((int)(reader.BytesConsumed - reader.TokenStartIndex));
        var scratch = ArrayPool<byte>.Shared.Rent(length);
        try
        {
            var encoded = reader.CopyString(scratch);
            if (Base64.DecodeFromUtf8InPlace(scratch.AsSpan(0, encoded), out var compressed) != OperationStatus.Done)
            {
                throw new JsonException("Invalid compressed drive page encoding.");
            }

            Require(Next(ref reader), JsonTokenType.EndArray);
            var page = GC.AllocateUninitializedArray<byte>(size);
            if (!BrotliDecoder.TryDecompress(scratch.AsSpan(0, compressed), page, out var written) || written != size)
            {
                throw new JsonException("Invalid compressed drive page.");
            }

            return page;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(scratch, true);
        }
    }

    /// <summary>Decodes one base64 value.</summary>
    /// <param name="reader">Current string token.</param>
    /// <returns>Decoded payload.</returns>
    /// <exception cref="JsonException">Invalid database page data.</exception>
    private static byte[] Decode(ref Utf8JsonReader reader) =>
        reader.TryGetBytesFromBase64(out var page) ? page : throw new JsonException("Invalid drive cache page.");

    /// <summary>Uses fast compression only when it saves at least one eighth of the payload.</summary>
    /// <param name="writer">Database row writer.</param>
    /// <param name="page">Packed index.</param>
    private static void WritePage(Utf8JsonWriter writer, byte[] page)
    {
        const int Quality = 1;
        const int Window = 18;
        const int Saving = 8;
        if (page.Length is < MinimumSize or > DrivePage.MaximumBytes)
        {
            writer.WriteBase64StringValue(page);
            return;
        }

        var limit = page.Length - (page.Length / Saving);
        var buffer = ArrayPool<byte>.Shared.Rent(limit);
        try
        {
            if (!BrotliEncoder.TryCompress(page, buffer.AsSpan(0, limit), out var written, Quality, Window))
            {
                writer.WriteBase64StringValue(page);
                return;
            }

            writer.WriteStartArray();
            writer.WriteNumberValue(page.Length);
            writer.WriteBase64StringValue(buffer.AsSpan(0, written));
            writer.WriteEndArray();
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer, true);
        }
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
