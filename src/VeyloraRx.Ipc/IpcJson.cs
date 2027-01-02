// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace VeyloraRx.Ipc;

/// <summary>Explicit AOT-safe wire JSON with closed, unambiguous object schemas.</summary>
internal static class IpcJson
{
    /// <summary>Correlation member name.</summary>
    private const string RequestIdProperty = "requestId";

    /// <summary>Request schema.</summary>
    private static readonly string[] RequestProperties = ["version", RequestIdProperty, "command", "arguments", "expectedRevision"];

    /// <summary>Response schema.</summary>
    private static readonly string[] ResponseProperties = [RequestIdProperty, "status", "revision", "result", "error"];

    /// <summary>Error schema.</summary>
    private static readonly string[] ErrorProperties = ["code", "message"];

    /// <summary>Writes one request.</summary>
    /// <param name="request">The request.</param>
    /// <returns>The encoded request.</returns>
    internal static ReadOnlyMemory<byte> SerializeRequest(IpcRequest request)
    {
        var output = new ArrayBufferWriter<byte>();
        using var writer = new Utf8JsonWriter(output);
        writer.WriteStartObject();
        writer.WriteNumber("version", request.Version);
        writer.WriteString(RequestIdProperty, request.RequestId);
        writer.WriteString("command", request.Command);
        if (request.Arguments is not null)
        {
            writer.WriteStartArray("arguments");
            foreach (var argument in request.Arguments)
            {
                writer.WriteStringValue(argument);
            }

            writer.WriteEndArray();
        }

        if (request.ExpectedRevision is { } revision)
        {
            writer.WriteNumber("expectedRevision", revision);
        }

        writer.WriteEndObject();
        writer.Flush();
        return output.WrittenMemory;
    }

    /// <summary>Encodes a pipe reply only when it can fit in one frame.</summary>
    /// <param name="response">The command response.</param>
    /// <returns>The encoded reply or empty memory when the reply is too large.</returns>
    internal static ReadOnlyMemory<byte> EncodeReplyFrame(IpcResponse response)
    {
        // JSON needs at least one byte per UTF-16 code unit, plus the envelope.
        if (response.Result?.Length >= IpcProtocol.MaximumFrameLength)
        {
            return default;
        }

        var bytes = SerializeResponse(response);
        return bytes.Length <= IpcProtocol.MaximumFrameLength ? bytes : default;
    }

    /// <summary>Writes one response.</summary>
    /// <param name="response">The response.</param>
    /// <returns>The encoded response.</returns>
    internal static ReadOnlyMemory<byte> SerializeResponse(IpcResponse response)
    {
        var output = new ArrayBufferWriter<byte>();
        using var writer = new Utf8JsonWriter(output);
        writer.WriteStartObject();
        writer.WriteString(RequestIdProperty, response.RequestId);
        writer.WriteString("status", response.Status);
        writer.WriteNumber("revision", response.Revision);
        if (response.Result is { } result)
        {
            writer.WriteString("result", result);
        }

        if (response.Error is { } error)
        {
            writer.WriteStartObject("error");
            writer.WriteString("code", error.Code);
            writer.WriteString("message", error.Message);
            writer.WriteEndObject();
        }

        writer.WriteEndObject();
        writer.Flush();
        return output.WrittenMemory;
    }

    /// <summary>Reads a request without reflection.</summary>
    /// <param name="bytes">The encoded request.</param>
    /// <returns>The request, or null for JSON null.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static IpcRequest? ParseRequest(ReadOnlyMemory<byte> bytes) => Parse(bytes, ReadRequest);

    /// <summary>Reads a response without reflection.</summary>
    /// <param name="bytes">The encoded response.</param>
    /// <returns>The response, or null for JSON null.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static IpcResponse? ParseResponse(ReadOnlyMemory<byte> bytes) => Parse(bytes, ReadResponse);

    /// <summary>Normalizes JSON value conversion failures to a protocol parse error.</summary>
    /// <typeparam name="T">The envelope type.</typeparam>
    /// <param name="bytes">The encoded envelope.</param>
    /// <param name="read">The object reader.</param>
    /// <returns>The decoded envelope.</returns>
    /// <exception cref="JsonException">The JSON does not conform to the envelope schema.</exception>
    private static T? Parse<T>(ReadOnlyMemory<byte> bytes, Func<JsonElement, T> read)
        where T : class
    {
        using var document = JsonDocument.Parse(bytes);
        if (document.RootElement.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        try
        {
            return read(document.RootElement);
        }
        catch (Exception exception) when (exception is InvalidOperationException or FormatException or OverflowException)
        {
            throw new JsonException("Invalid protocol value.", exception);
        }
    }

    /// <summary>Reads request fields with the same defaults used by the validator.</summary>
    /// <param name="element">The request object.</param>
    /// <returns>The request envelope.</returns>
    private static IpcRequest ReadRequest(JsonElement element)
    {
        var properties = ReadObject(element, RequestProperties);
        _ = properties.TryGetProperty("arguments"u8, out var arguments);
        string[]? values = null;
        if (arguments.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined) && arguments.GetArrayLength() <= CommandTopics.MaximumArguments)
        {
            var count = arguments.GetArrayLength();
            values = count == 0 ? Array.Empty<string>() : new string[count];
            var index = 0;
            foreach (var argument in arguments.EnumerateArray())
            {
                values[index] = argument.GetString()!;
                index++;
            }
        }

        return new(
            checked((int)ReadInteger(properties, "version"u8).GetValueOrDefault()),
            ReadString(properties, "requestId"u8)!,
            ReadString(properties, "command"u8)!,
            values!,
            ReadInteger(properties, "expectedRevision"u8));
    }

    /// <summary>Reads response fields.</summary>
    /// <param name="element">The response object.</param>
    /// <returns>The response envelope.</returns>
    private static IpcResponse ReadResponse(JsonElement element)
    {
        var properties = ReadObject(element, ResponseProperties);
        _ = properties.TryGetProperty("error"u8, out var error);
        IpcError? parsedError = null;
        if (error.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined))
        {
            var fields = ReadObject(error, ErrorProperties);
            parsedError = new(ReadString(fields, "code"u8)!, ReadString(fields, "message"u8)!);
        }

        return new(
            ReadString(properties, "requestId"u8)!,
            ReadString(properties, "status"u8)!,
            ReadInteger(properties, "revision"u8).GetValueOrDefault(),
            ReadString(properties, "result"u8),
            parsedError);
    }

    /// <summary>Rejects unknown and duplicate members instead of accepting ambiguous requests.</summary>
    /// <param name="element">The object.</param>
    /// <param name="allowed">The allowed names.</param>
    /// <returns>The validated object.</returns>
    /// <exception cref="JsonException">A member is unknown or repeated.</exception>
    private static JsonElement ReadObject(JsonElement element, string[] allowed)
    {
        var seen = 0;
        foreach (var property in element.EnumerateObject())
        {
            var index = 0;
            while (index < allowed.Length && !property.NameEquals(allowed[index]))
            {
                index++;
            }

            var bit = 1 << index;
            if (index == allowed.Length || (seen & bit) != 0)
            {
                throw new JsonException("Unknown or duplicate protocol member.");
            }

            seen |= bit;
        }

        return element;
    }

    /// <summary>Reads an optional string field.</summary>
    /// <param name="properties">The object members.</param>
    /// <param name="name">The field name.</param>
    /// <returns>The string or null when absent.</returns>
    private static string? ReadString(JsonElement properties, ReadOnlySpan<byte> name)
    {
        _ = properties.TryGetProperty(name, out var value);
        return value.ValueKind == JsonValueKind.Undefined ? null : value.GetString();
    }

    /// <summary>Reads an optional integer field.</summary>
    /// <param name="properties">The object members.</param>
    /// <param name="name">The field name.</param>
    /// <returns>The integer or null when absent.</returns>
    private static long? ReadInteger(JsonElement properties, ReadOnlySpan<byte> name)
    {
        _ = properties.TryGetProperty(name, out var value);
        return value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined ? null : value.GetInt64();
    }
}
