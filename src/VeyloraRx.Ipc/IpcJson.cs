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
        var arguments = properties.GetValueOrDefault("arguments");
        string[]? values = null;
        if (arguments.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined))
        {
            values = new string[arguments.GetArrayLength()];
            var index = 0;
            foreach (var argument in arguments.EnumerateArray())
            {
                values[index] = argument.GetString()!;
                index++;
            }
        }

        return new(
            checked((int)ReadInteger(properties, "version").GetValueOrDefault()),
            ReadString(properties, RequestIdProperty)!,
            ReadString(properties, "command")!,
            values!,
            ReadInteger(properties, "expectedRevision"));
    }

    /// <summary>Reads response fields.</summary>
    /// <param name="element">The response object.</param>
    /// <returns>The response envelope.</returns>
    private static IpcResponse ReadResponse(JsonElement element)
    {
        var properties = ReadObject(element, ResponseProperties);
        var error = properties.GetValueOrDefault("error");
        IpcError? parsedError = null;
        if (error.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined))
        {
            var fields = ReadObject(error, ErrorProperties);
            parsedError = new(ReadString(fields, "code")!, ReadString(fields, "message")!);
        }

        return new(
            ReadString(properties, RequestIdProperty)!,
            ReadString(properties, "status")!,
            ReadInteger(properties, "revision").GetValueOrDefault(),
            ReadString(properties, "result"),
            parsedError);
    }

    /// <summary>Rejects unknown and duplicate members instead of accepting ambiguous requests.</summary>
    /// <param name="element">The object.</param>
    /// <param name="allowed">The allowed names.</param>
    /// <returns>The member table.</returns>
    /// <exception cref="JsonException">A member is unknown or repeated.</exception>
    private static Dictionary<string, JsonElement> ReadObject(JsonElement element, string[] allowed)
    {
        var properties = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var property in element.EnumerateObject())
        {
            if (Array.IndexOf(allowed, property.Name) < 0 || !properties.TryAdd(property.Name, property.Value))
            {
                throw new JsonException("Unknown or duplicate protocol member.");
            }
        }

        return properties;
    }

    /// <summary>Reads an optional string field.</summary>
    /// <param name="properties">The object members.</param>
    /// <param name="name">The field name.</param>
    /// <returns>The string or null when absent.</returns>
    private static string? ReadString(Dictionary<string, JsonElement> properties, string name)
    {
        var value = properties.GetValueOrDefault(name);
        return value.ValueKind == JsonValueKind.Undefined ? null : value.GetString();
    }

    /// <summary>Reads an optional integer field.</summary>
    /// <param name="properties">The object members.</param>
    /// <param name="name">The field name.</param>
    /// <returns>The integer or null when absent.</returns>
    private static long? ReadInteger(Dictionary<string, JsonElement> properties, string name)
    {
        var value = properties.GetValueOrDefault(name);
        return value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined ? null : value.GetInt64();
    }
}
