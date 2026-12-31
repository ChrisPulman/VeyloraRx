// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace VeyloraRx.Settings;

/// <summary>Native AOT compatible JSON metadata.</summary>
[System.Diagnostics.DebuggerDisplay("SettingsJsonContext: {ToString(),nq}")]
public sealed class SettingsJsonContext : JsonSerializerContext
{
    /// <summary>Initializes a new instance of the <see cref="SettingsJsonContext"/> class.</summary>
    public SettingsJsonContext()
        : this(new JsonSerializerOptions { WriteIndented = true })
    {
    }

    /// <summary>Initializes a new instance of the <see cref="SettingsJsonContext"/> class.</summary>
    /// <param name="options">Serializer options.</param>
    public SettingsJsonContext(JsonSerializerOptions options)
        : base(options)
    {
        UserSettings = JsonMetadataServices.CreateValueInfo<UserSettings>(Options, new UserSettingsConverter());
    }

    /// <summary>Gets the shared settings context.</summary>
    public static SettingsJsonContext Default { get; } = new();

    /// <summary>Gets settings metadata.</summary>
    public JsonTypeInfo<UserSettings> UserSettings { get; }

    /// <inheritdoc/>
    protected override JsonSerializerOptions? GeneratedSerializerOptions => null;

    /// <inheritdoc/>
    public override JsonTypeInfo? GetTypeInfo(Type type) => type == typeof(UserSettings) ? UserSettings : null;
}
