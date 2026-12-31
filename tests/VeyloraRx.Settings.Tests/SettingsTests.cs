// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;
using VeyloraRx.Settings;

namespace VeyloraRx.Settings.Tests;

/// <summary>Settings persistence and validation contracts.</summary>
[System.Diagnostics.DebuggerDisplay("Settings tests")]
public sealed class SettingsTests
{
    /// <summary>Startup recovery preserves the original and disables takeover.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task StartupRecovery()
    {
        const int OversizeFile = 1_048_577;
        const string UnsupportedSchema = "{\"schemaVersion\":2}";
        const string Message = "message";
        var directory = Path.Combine(Path.GetTempPath(), $"VeyloraRx-{Guid.NewGuid():N}");
        _ = Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "settings.json");
        try
        {
            var store = new SettingsStore(path);
            var initial = store.LoadForStartup();
            await Assert.That(initial.Recovery).IsEqualTo(SettingsRecovery.None);
            await Assert.That(initial.Error).IsNull();
            store.Save(new UserSettings { Theme = "Dark" });
            store.Save(new());
            var backup = await File.ReadAllTextAsync($"{path}.bak");
            foreach (var damaged in new[] { "{", "null", UnsupportedSchema, "{\"theme\":\"invalid\"}", new string(' ', OversizeFile) })
            {
                await File.WriteAllTextAsync(path, damaged);
                var recovered = store.LoadForStartup();
                await Assert.That(recovered.Recovery).IsEqualTo(SettingsRecovery.Backup);
                await Assert.That(recovered.Error).IsNotNull();
                await Assert.That(recovered.Settings.Theme).IsEqualTo("Dark");
                await Assert.That(recovered.Settings.Takeover).IsFalse();
                await Assert.That(() => store.Save(recovered.Settings)).Throws<SettingsConflictException>();
                await Assert.That(await File.ReadAllTextAsync(path)).IsEqualTo(damaged);
                await Assert.That(await File.ReadAllTextAsync($"{path}.bak")).IsEqualTo(backup);
            }

            await File.WriteAllTextAsync($"{path}.bak", "{");
            var defaults = store.LoadForStartup();
            await Assert.That(defaults.Recovery).IsEqualTo(SettingsRecovery.Defaults);
            await Assert.That(defaults.Settings.Takeover).IsFalse();
            await File.WriteAllTextAsync($"{path}.bak", "null");
            await Assert.That(store.LoadForStartup().Recovery).IsEqualTo(SettingsRecovery.Defaults);
            await File.WriteAllTextAsync($"{path}.bak", UnsupportedSchema);
            await Assert.That(store.LoadForStartup().Recovery).IsEqualTo(SettingsRecovery.Defaults);
            File.Delete($"{path}.bak");
            defaults = store.LoadForStartup();
            await Assert.That(defaults.Recovery).IsEqualTo(SettingsRecovery.Defaults);
            store.Save(defaults.Settings, true);
            await Assert.That(store.Reload().Takeover).IsFalse();
            store.Save(new());
            var cause = new InvalidOperationException("cause");
            await Assert.That(new SettingsConflictException(Message).Message).IsEqualTo(Message);
            await Assert.That(new SettingsConflictException(Message, cause).InnerException).IsEqualTo(cause);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    /// <summary>Verifies the complete persistence lifecycle.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task RoundTripAndConflicts()
    {
        const int OversizeFile = 1_048_577;
        var directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"VeyloraRx-settings-{Guid.NewGuid():N}");
        var path = System.IO.Path.Combine(directory, "settings.json");
        try
        {
            var store = new SettingsStore(path);
            await Assert.That(store.Path).IsEqualTo(path);
            await Assert.That(store.Load().Takeover).IsTrue();
            _ = Directory.CreateDirectory(directory);
            await File.WriteAllTextAsync(path, "{}");
            await Assert.That(() => store.Save(new())).Throws<InvalidOperationException>();
            File.Delete(path);
            var settings = new UserSettings
            {
                Theme = "Dark", Layout = "Compact", Displays = "Primary", Pins = ["app"], ClipboardHistory = true, DockEdge = "left", ShowClock = false,
                DockReserve = false, DockAutoHide = true, BarEdge = "bottom", WindowsIndex = false,
                NotificationAccess = true, AutomaticUpdates = true,
            };
            store.Save(settings);
            await Assert.That(store.Reload().Theme).IsEqualTo("Dark");
            await Assert.That(store.Current.Layout).IsEqualTo("Compact");
            await Assert.That(store.Current.Displays).IsEqualTo("Primary");
            await Assert.That(store.Current.ClipboardHistory).IsTrue();
            store.Current.Pins[0] = "detached";
            await Assert.That(store.Current.Pins[0]).IsEqualTo("app");
            store.Save(settings with { Theme = "Light" });
            await Assert.That(File.Exists($"{path}.bak")).IsTrue();
            await File.WriteAllTextAsync(path, "{\"theme\":\"Midnight\"}");
            await Assert.That(() => store.Save(settings)).Throws<InvalidOperationException>();
            await Assert.That(store.Reload().Theme).IsEqualTo("Midnight");
            File.Delete(path);
            await Assert.That(() => store.Save(settings)).Throws<InvalidOperationException>();
            store.Save(settings, true);
            await File.WriteAllTextAsync(path, "{}");
            store.Save(settings, true);
            await Assert.That(store.Reload().ShowClock).IsFalse();
            await Assert.That(store.Current.DockReserve).IsFalse();
            await Assert.That(store.Current.DockAutoHide).IsTrue();
            await Assert.That(store.Current.WindowsIndex).IsFalse();
            await Assert.That(store.Current.NotificationAccess).IsTrue();
            await Assert.That(store.Current.AutomaticUpdates).IsTrue();
            await File.WriteAllTextAsync(path, "null");
            await Assert.That(() => store.Reload()).Throws<JsonException>();
            await File.WriteAllTextAsync(path, "{");
            await Assert.That(() => store.Reload()).Throws<JsonException>();
            await File.WriteAllTextAsync(path, "{\"schemaVersion\":2}");
            await Assert.That(() => store.Reload()).Throws<ArgumentException>();
            await Assert.That(store.Current.Theme).IsEqualTo("Dark");
            var oversized = new string(' ', OversizeFile);
            await File.WriteAllTextAsync(path, oversized);
            await Assert.That(() => store.Reload()).Throws<IOException>();
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    /// <summary>Verifies shared validation rejects invalid public fields.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task Validation()
    {
        const string Invalid = "invalid";
        const int NewerSchema = 2;
        const int OversizeIdentity = 4097;
        const int ColorTokenLength = 7;
        SettingsValidator.Validate(new());
        SettingsValidator.Validate(new() { Layout = "Spacious", Displays = "Active" });
        foreach (var theme in ThemePresets.Names)
        {
            SettingsValidator.Validate(new UserSettings { Theme = theme });
            await Assert.That(ThemePresets.Resolve(theme, true).Accent.Length).IsEqualTo(ColorTokenLength);
        }

        await Assert.That(ThemePresets.Resolve("System", false)).IsEqualTo(ThemePresets.Resolve("Light", false));
        await Assert.That(ThemePresets.Resolve("Dark", true).Background).IsEqualTo("#202020");
        await Assert.That(ThemePresets.Resolve("Dark", true).Foreground).IsEqualTo("#FAFAFA");
        await Assert.That(static () => ThemePresets.Resolve("bad", false)).Throws<ArgumentException>();

        foreach (var edge in new[] { "left", "right", "top", "bottom" })
        {
            SettingsValidator.Validate(new UserSettings { DockEdge = edge, BarEdge = edge });
        }

        await Assert.That(static () => SettingsValidator.Validate(null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => new SettingsStore(" ")).Throws<ArgumentException>();
        foreach (var settings in new[]
        {
            new UserSettings { SchemaVersion = NewerSchema }, new UserSettings { Theme = "unknown" },
            new UserSettings { Layout = Invalid }, new UserSettings { Displays = Invalid },
            new UserSettings { DockEdge = Invalid }, new UserSettings { BarEdge = Invalid },
            new UserSettings { RevealShortcut = Invalid }, new UserSettings { Pins = null! },
            new UserSettings { Pins = new string[257] }, new UserSettings { Pins = [" "] },
            new UserSettings { Pins = [new string('x', OversizeIdentity)] }, new UserSettings { Pins = ["a", "A"] },
        })
        {
            await Assert.That(() => SettingsValidator.Validate(settings)).Throws<ArgumentException>();
        }
    }

    /// <summary>Verifies compatibility defaults, extension fields and explicit AOT metadata.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task JsonCompatibility()
    {
        var context = new SettingsJsonContext();
        await Assert.That(context.GetTypeInfo(typeof(UserSettings))).IsEqualTo(context.UserSettings);
        await Assert.That(context.GetTypeInfo(typeof(string))).IsNull();
        await Assert.That(() => JsonSerializer.Deserialize("{\"takeover\":1}", context.UserSettings)).Throws<JsonException>();
        await Assert.That(() => JsonSerializer.Deserialize("{\"schemaVersion\":1e100}", context.UserSettings)).Throws<JsonException>();
        var defaults = JsonSerializer.Deserialize("{\"future\":{\"nested\":[1]},\"pins\":[]}", context.UserSettings)!;
        await Assert.That(defaults.Layout).IsEqualTo("Balanced");
        await Assert.That(defaults.Displays).IsEqualTo("All");
        var invalid = JsonSerializer.Deserialize("{\"pins\":null}", context.UserSettings)!;
        await Assert.That(() => SettingsValidator.Validate(invalid)).Throws<ArgumentException>();
        var selected = defaults with { Layout = "Spacious", Displays = "Active" };
        var json = JsonSerializer.Serialize(selected, context.UserSettings);
        var reloaded = JsonSerializer.Deserialize(json, context.UserSettings)!;
        await Assert.That(reloaded.Layout).IsEqualTo(selected.Layout);
        await Assert.That(reloaded.Displays).IsEqualTo(selected.Displays);
    }

    /// <summary>Verifies platform theme tokens, selection, validation and persistence.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task PlatformThemes()
    {
        var families = new[]
        {
            (Name: "Windows11", Family: ThemeFamily.Windows, Light: new ThemePalette("#F3F6FC", "#182335", "#005FB8"), Dark: new ThemePalette("#20242C", "#F4F7FD", "#65BFFF")),
            (Name: "macOS27", Family: ThemeFamily.Mac, Light: new ThemePalette("#F5F3FC", "#241D36", "#6441C1"), Dark: new ThemePalette("#1B1926", "#FAF7FF", "#BEA3FF")),
            (Name: "Plasma45", Family: ThemeFamily.Plasma, Light: new ThemePalette("#EFF1F4", "#23262B", "#00679C"), Dark: new ThemePalette("#23262B", "#EFF3F7", "#49BCFF")),
        };
        var context = new SettingsJsonContext();
        const int PresetCount = 14;
        await Assert.That(ThemePresets.Names.Count).IsEqualTo(PresetCount);
        foreach (var (name, family, light, dark) in families)
        {
            await Assert.That(ThemePresets.Resolve(name, false)).IsEqualTo(light);
            await Assert.That(ThemePresets.Resolve(name, true)).IsEqualTo(dark);
            await Assert.That(ThemePresets.Resolve($"{name}Light", true)).IsEqualTo(light);
            await Assert.That(ThemePresets.Resolve($"{name}Dark", false)).IsEqualTo(dark);
            foreach (var variant in new[] { name, $"{name}Light", $"{name}Dark" })
            {
                await Assert.That(ThemePresets.Family(variant)).IsEqualTo(family);
                var settings = new UserSettings { Theme = variant };
                SettingsValidator.Validate(settings);
                var json = JsonSerializer.Serialize(settings, context.UserSettings);
                var roundTrip = JsonSerializer.Deserialize(json, context.UserSettings)!;
                SettingsValidator.Validate(roundTrip);
                await Assert.That(roundTrip.Theme).IsEqualTo(variant);
            }
        }

        const int LegacyPresetCount = 5;
        for (var index = 0; index < LegacyPresetCount; index++)
        {
            await Assert.That(ThemePresets.Family(ThemePresets.Names[index])).IsEqualTo(ThemeFamily.VeyloraRx);
        }

        await Assert.That(ThemePresets.Family("unknown")).IsEqualTo(ThemeFamily.VeyloraRx);

        foreach (var invalid in new[] { "windows11", "Windows", "macOS", "Plasma", "macOS27light", string.Empty })
        {
            await Assert.That(() => SettingsValidator.Validate(new UserSettings { Theme = invalid })).Throws<ArgumentException>();
            await Assert.That(() => ThemePresets.Resolve(invalid, false)).Throws<ArgumentException>();
        }

        foreach (var name in ThemePresets.Names)
        {
            for (var index = 0; index < name.Length; index++)
            {
                var invalid = string.Create(name.Length, (name, index), static (characters, state) =>
                {
                    state.name.AsSpan().CopyTo(characters);
                    characters[state.index] = characters[state.index] == 'x' ? 'y' : 'x';
                });
                await Assert.That(ThemePresets.Family(invalid)).IsEqualTo(ThemeFamily.VeyloraRx);
                await Assert.That(() => ThemePresets.Resolve(invalid, false)).Throws<ArgumentException>();
            }
        }

        await Assert.That(ThemePresets.Family(null!)).IsEqualTo(ThemeFamily.VeyloraRx);
        await Assert.That(static () => ThemePresets.Resolve(null!, false)).Throws<ArgumentException>();
    }
}
