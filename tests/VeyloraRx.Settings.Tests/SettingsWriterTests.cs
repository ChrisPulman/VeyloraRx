// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Settings.Tests;

/// <summary>Checks write contention and publication against an isolated settings directory.</summary>
[System.Diagnostics.DebuggerDisplay("{Target}")]
public sealed class SettingsWriterTests : IDisposable
{
    /// <summary>Private files owned by one test.</summary>
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory();

    /// <summary>Gets the shared target of independent stores.</summary>
    private string Target => Path.Join(_directory.FullName, "settings.json");

    /// <summary>Repeated application of a preference keeps the previous useful recovery point.</summary>
    /// <returns>Checks reader sharing, lock contention and detached pin snapshots.</returns>
    [Test]
    public async Task Save_RepeatedPreferences_PreservesDistinctBackup()
    {
        var store = new SettingsStore(Target);
        const string SecondPin = "second";
        var original = new UserSettings { Takeover = false, Pins = ["first"] };
        store.Save(original);
        var previous = await File.ReadAllBytesAsync(Target);
        var next = original with { Pins = [SecondPin] };
        store.Save(next);
        var replay = store.Current;
        using (File.OpenHandle(Target))
        {
            store.Save(replay);
        }

        replay.Pins[0] = "detached";
        await Assert.That(store.Current.Pins[0]).IsEqualTo(SecondPin);
        await Assert.That(store.Reload().Pins[0]).IsEqualTo(SecondPin);
        using (File.OpenHandle($"{Target}.lock", FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            await Assert.That(() => store.Save(next)).Throws<IOException>();
        }

        var backup = await File.ReadAllBytesAsync($"{Target}.bak");
        await Assert.That(backup.AsSpan().SequenceEqual(previous)).IsTrue();
        await Assert.That(_directory.GetFiles("*.tmp")).IsEmpty();
    }

    /// <summary>Checks every block of an unchanged proposal against the original hand-edited file.</summary>
    /// <returns>Checks external edits, missing primaries and deliberate replacement.</returns>
    [Test]
    public async Task Save_ReplayedSnapshot_DetectsLateEdits()
    {
        const int Padding = 9_000;
        var store = new SettingsStore(Target);
        var prefix = new string(' ', Padding);
        var original = $"{prefix}{{\"theme\":\"Dark\"}}";
        var edited = $"{prefix}{{\"theme\":\"Dusk\"}}";
        await File.WriteAllTextAsync(Target, original);
        var loaded = store.Load();
        store.Save(loaded);
        await Assert.That(await File.ReadAllTextAsync(Target)).IsEqualTo(original);
        await Assert.That(File.Exists($"{Target}.bak")).IsFalse();
        await File.WriteAllTextAsync(Target, edited);
        await Assert.That(() => store.Save(loaded)).Throws<SettingsConflictException>();
        await Assert.That(await File.ReadAllTextAsync(Target)).IsEqualTo(edited);
        store.Save(loaded, true);
        await Assert.That(await File.ReadAllTextAsync($"{Target}.bak")).IsEqualTo(edited);
        File.Move(Target, Path.Join(_directory.FullName, "moved.json"));
        await Assert.That(() => store.Save(loaded)).Throws<SettingsConflictException>();
        await Assert.That(File.Exists(Target)).IsFalse();
    }

    /// <summary>A repaired theme survives a restart without changing the original fallback snapshot.</summary>
    /// <returns>Checks clean startup metadata and the resolved high contrast palette.</returns>
    [Test]
    public async Task Save_RepairedTheme_RestartsWithoutRecovery()
    {
        var store = new SettingsStore(Target);
        await File.WriteAllTextAsync(Target, "{");
        var startup = store.LoadForStartup();
        var palette = ThemePresets.Resolve(startup.Settings.Theme, false);
        var repaired = startup with
        {
            Settings = startup.Settings with { Theme = "HighContrast" },
            Recovery = SettingsRecovery.None,
            Error = null,
        };
        store.Save(repaired.Settings, true);
        store.Save(repaired.Settings);
        var restarted = new SettingsStore(Target).LoadForStartup();
        await Assert.That(restarted.Recovery).IsEqualTo(repaired.Recovery);
        await Assert.That(restarted.Error).IsNull();
        await Assert.That(restarted.Settings.Takeover).IsFalse();
        await Assert.That(restarted.Settings.Theme).IsEqualTo(repaired.Settings.Theme);
        var contrast = palette with { Background = "#000000", Foreground = "#FFFFFF", Accent = "#FFFF00" };
        await Assert.That(ThemePresets.Resolve(restarted.Settings.Theme, false)).IsEqualTo(contrast);
        await Assert.That(startup.Recovery).IsEqualTo(SettingsRecovery.Defaults);
        await Assert.That(startup.Error).IsNotNull();
        await Assert.That(palette).IsNotEqualTo(contrast);
    }

    /// <summary>Even explicit overwrite must wait for an active writer to release its handle.</summary>
    /// <param name="existing">Whether the shared revision already exists.</param>
    /// <returns>Contention, conflict and recovery assertions.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Save_CompetingStores_PreservesWinnerAndBackup(bool existing)
    {
        var first = new SettingsStore(Target);
        var second = new SettingsStore(Target);
        if (existing)
        {
            first.Save(new());
        }

        var original = second.Load();
        var winner = original with { Theme = "Dark" };
        var other = original with { Theme = "Light" };
        var backup = $"{Target}.bak";
        using (File.OpenHandle($"{Target}.lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
        {
            await Assert.That(() => second.Save(other)).Throws<IOException>();
            await Assert.That(() => second.Save(other, true)).Throws<IOException>();
            await Assert.That(File.Exists(Target)).IsEqualTo(existing);
            await Assert.That(File.Exists(backup)).IsFalse();
            await Assert.That(second.Current.Theme).IsEqualTo(original.Theme);
            var independent = new SettingsStore(Path.Join(_directory.FullName, "other.json"));
            independent.Save(other);
            await Assert.That(independent.Reload().Theme).IsEqualTo(other.Theme);
        }

        first.Save(winner);
        var published = await File.ReadAllBytesAsync(Target);
        await Assert.That(() => second.Save(other)).Throws<SettingsConflictException>();
        await Assert.That(second.Current.Theme).IsEqualTo(original.Theme);
        await Assert.That(File.Exists(backup)).IsEqualTo(existing);
        await Assert.That(first.Reload().Theme).IsEqualTo(winner.Theme);
        second.Save(other, true);
        await Assert.That(first.Reload().Theme).IsEqualTo(other.Theme);
        var saved = await File.ReadAllBytesAsync(backup);
        await Assert.That(saved.AsSpan().SequenceEqual(published)).IsTrue();
        await Assert.That(_directory.GetFiles("*.tmp")).IsEmpty();
    }

    /// <summary>Repairing an unreadable primary preserves the verified fallback for a second failure.</summary>
    /// <returns>Checks the displaced file, backup and takeover policy.</returns>
    [Test]
    public async Task Save_RecoveryOverwrite_KeepsKnownGoodBackup()
    {
        var store = new SettingsStore(Target);
        store.Save(new() { Theme = "Dark" });
        store.Save(new());
        var backup = $"{Target}.bak";
        var original = await File.ReadAllBytesAsync(backup);
        const string Damaged = "{";
        await File.WriteAllTextAsync(Target, Damaged);
        var recovered = store.LoadForStartup();
        await Assert.That(recovered.Recovery).IsEqualTo(SettingsRecovery.Backup);
        store.Save(recovered.Settings, true);
        await Assert.That(store.Reload().Takeover).IsFalse();
        var retained = await File.ReadAllBytesAsync(backup);
        await Assert.That(retained.AsSpan().SequenceEqual(original)).IsTrue();
        var displaced = _directory.GetFiles("settings.json.replaced.*");
        await Assert.That(displaced.Length).IsEqualTo(1);
        await Assert.That(await File.ReadAllTextAsync(displaced[0].FullName)).IsEqualTo(Damaged);
        await File.WriteAllTextAsync(Target, Damaged);
        var again = new SettingsStore(Target).LoadForStartup();
        await Assert.That(again.Recovery).IsEqualTo(SettingsRecovery.Backup);
        await Assert.That(again.Settings.Theme).IsEqualTo("Dark");
        await Assert.That(again.Settings.Takeover).IsFalse();
    }

    /// <summary>Escaped strings cannot produce a revision that the bounded reader refuses.</summary>
    /// <returns>Assertions on disk and in-memory state.</returns>
    [Test]
    public async Task Save_EncodedLimitExceeded_LeavesReadableSettings()
    {
        const int PinCount = 256;
        const int FillLength = 4090;
        var store = new SettingsStore(Target);
        store.Save(new());
        var original = await File.ReadAllBytesAsync(Target);
        var pins = new string[PinCount];
        var fill = new string('界', FillLength);
        for (var index = 0; index < pins.Length; index++)
        {
            pins[index] = $"{index}{fill}";
        }

        await Assert.That(() => store.Save(new() { Pins = pins }, true)).Throws<IOException>();
        await Assert.That(store.Current.Pins).IsEmpty();
        await Assert.That(store.Reload().Pins).IsEmpty();
        await Assert.That(File.Exists($"{Target}.bak")).IsFalse();
        var retained = await File.ReadAllBytesAsync(Target);
        await Assert.That(retained.AsSpan().SequenceEqual(original)).IsTrue();
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _directory.Delete(true);
}
