// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace VeyloraRx.Settings;

/// <summary>Serialized, validated settings persistence with explicit external-edit conflict handling.</summary>
[System.Diagnostics.DebuggerDisplay("SettingsStore: {Path}")]
public sealed class SettingsStore
{
    /// <summary>Maximum accepted file size.</summary>
    private const int MaximumBytes = 1024 * 1024;

    /// <summary>Serializes access to settings state.</summary>
    private readonly Lock _gate = new();

    /// <summary>Original revision for conflict detection.</summary>
    private byte[]? _loadedBytes;

    /// <summary>Whether recovery requires an explicit replacement of the original file.</summary>
    private bool _recoveryRequiresOverwrite;

    /// <summary>Last validated snapshot.</summary>
    private UserSettings _current = new();

    /// <summary>Initializes a new instance of the <see cref="SettingsStore"/> class.</summary>
    /// <param name="path">Path to the editable settings file.</param>
    public SettingsStore(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        Path = System.IO.Path.GetFullPath(path);
    }

    /// <summary>Gets the absolute settings path.</summary>
    public string Path { get; }

    /// <summary>Gets a detached snapshot of the last validated preferences.</summary>
    public UserSettings Current
    {
        get
        {
            lock (_gate)
            {
                return _current with { Pins = (string[])_current.Pins.Clone() };
            }
        }
    }

    /// <summary>Loads validated settings or compiled defaults when the file is absent.</summary>
    /// <returns>A detached validated snapshot.</returns>
    /// <exception cref="JsonException">Thrown when <c>JsonSerializer.Deserialize(bytes, SettingsJsonContext.Default.UserSettings)</c> is <see langword="null"/>.</exception>
    /// <exception cref="JsonException">The document does not contain settings.</exception>
    public UserSettings Load()
    {
        lock (_gate)
        {
            var bytes = ReadBytes();
            var candidate = bytes is null
                ? new UserSettings()
                : JsonSerializer.Deserialize(bytes, SettingsJsonContext.Default.UserSettings) ?? throw new JsonException("settings: expected an object.");
            SettingsValidator.Validate(candidate);
            _current = candidate;
            _loadedBytes = bytes;
            _recoveryRequiresOverwrite = false;
            return Current;
        }
    }

    /// <summary>Loads startup settings, falling back safely when the primary file is invalid.</summary>
    /// <returns>The validated snapshot and any recovery information.</returns>
    public SettingsStartupResult LoadForStartup()
    {
        lock (_gate)
        {
            try
            {
                return new(Load(), SettingsRecovery.None, null);
            }
            catch (Exception error) when (error is JsonException or ArgumentException or IOException or UnauthorizedAccessException)
            {
                UserSettings recovered = new();
                var source = SettingsRecovery.Defaults;
                try
                {
                    var backup = ReadBytes($"{Path}.bak");
                    if (backup is not null)
                    {
                        var candidate = JsonSerializer.Deserialize(backup, SettingsJsonContext.Default.UserSettings);
                        if (candidate is not null)
                        {
                            SettingsValidator.Validate(candidate);
                            recovered = candidate;
                            source = SettingsRecovery.Backup;
                        }
                    }
                }
                catch (Exception backupError) when (backupError is JsonException or ArgumentException or IOException or UnauthorizedAccessException)
                {
                    // Keep safe defaults when the backup cannot be validated.
                }

                _current = recovered with { Takeover = false };
                _loadedBytes = null;
                _recoveryRequiresOverwrite = true;
                return new(Current, source, error);
            }
        }
    }

    /// <summary>Explicitly accepts external edits through the same validated load path.</summary>
    /// <returns>The reloaded preferences.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public UserSettings Reload() => Load();

    /// <summary>Saves preferences while preserving external edits.</summary>
    /// <param name="settings">Preferences to save.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Save(UserSettings settings) => Save(settings, false);

    /// <summary>Saves validated settings atomically and retains the previous file as .bak.</summary>
    /// <param name="settings">Preferences to persist.</param>
    /// <param name="overwriteExternalChanges">Whether explicitly approved external edits may be overwritten.</param>
    /// <exception cref="SettingsConflictException">External edits or startup recovery require explicit replacement.</exception>
    public void Save(UserSettings settings, bool overwriteExternalChanges)
    {
        SettingsValidator.Validate(settings);
        lock (_gate)
        {
            if (!overwriteExternalChanges && _recoveryRequiresOverwrite)
            {
                throw new SettingsConflictException();
            }

            var diskBytes = overwriteExternalChanges ? null : ReadBytes();
            if (!overwriteExternalChanges && !EqualBytes(diskBytes, _loadedBytes))
            {
                throw new SettingsConflictException();
            }

            var diskExists = overwriteExternalChanges ? File.Exists(Path) : diskBytes is not null;

            var snapshot = settings with { Pins = (string[])settings.Pins.Clone() };
            var bytes = JsonSerializer.SerializeToUtf8Bytes(snapshot, SettingsJsonContext.Default.UserSettings);
            var directory = System.IO.Path.GetDirectoryName(Path)!;
            _ = Directory.CreateDirectory(directory);
            var temporary = System.IO.Path.Combine(directory, $".{System.IO.Path.GetFileName(Path)}.{Guid.NewGuid():N}.tmp");
            try
            {
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(bytes);
                    stream.Flush(true);
                }

                if (!diskExists)
                {
                    File.Move(temporary, Path);
                }
                else
                {
                    File.Replace(temporary, Path, $"{Path}.bak");
                }

                _loadedBytes = bytes;
                _current = snapshot;
                _recoveryRequiresOverwrite = false;
            }
            finally
            {
                File.Delete(temporary);
            }
        }
    }

    /// <summary>Compares revisions including missing files.</summary>
    /// <param name="left">First revision.</param>
    /// <param name="right">Second revision.</param>
    /// <returns>Whether both revisions match.</returns>
    private static bool EqualBytes(byte[]? left, byte[]? right) => left is null ? right is null : right is not null && left.AsSpan().SequenceEqual(right);

    /// <summary>Reads a bounded file revision from the specified path.</summary>
    /// <param name="path">The file path.</param>
    /// <returns>The bytes or null for a missing file.</returns>
    /// <exception cref="IOException">The file is too large.</exception>
    private static byte[]? ReadBytes(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length > MaximumBytes)
        {
            throw new IOException("settings: file exceeds the 1 MiB limit.");
        }

        var bytes = new byte[(int)stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    /// <summary>Reads the primary file revision.</summary>
    /// <returns>The bytes or null for a missing file.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private byte[]? ReadBytes() => ReadBytes(Path);
}
