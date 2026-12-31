// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;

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

    /// <summary>Atomically saves preferences, preserving the backup during startup repair.</summary>
    /// <param name="settings">Preferences to persist.</param>
    /// <param name="overwriteExternalChanges">Whether explicitly approved external edits may be overwritten.</param>
    /// <exception cref="SettingsConflictException">External edits or startup recovery require explicit replacement.</exception>
    /// <exception cref="IOException">The writer is busy, the revision exceeds the read limit or publication failed.</exception>
    public void Save(UserSettings settings, bool overwriteExternalChanges)
    {
        SettingsValidator.Validate(settings);
        lock (_gate)
        {
            if (!overwriteExternalChanges && _recoveryRequiresOverwrite)
            {
                throw new SettingsConflictException();
            }

            var pins = settings.Pins.AsSpan().SequenceEqual(_current.Pins) ? _current.Pins : (string[])settings.Pins.Clone();
            var snapshot = settings with { Pins = pins };
            if (!overwriteExternalChanges && _loadedBytes is not null && snapshot == _current)
            {
                using var reservation = ReserveWriter();
                VerifyRevision();
                return;
            }

            var bytes = JsonSerializer.SerializeToUtf8Bytes(snapshot, SettingsJsonContext.Default.UserSettings);
            RequireBounded(bytes.Length);
            var directory = System.IO.Path.GetDirectoryName(Path)!;
            _ = Directory.CreateDirectory(directory);
            using var writer = ReserveWriter();
            Publish(directory, bytes, overwriteExternalChanges);
            _loadedBytes = bytes;
            _current = snapshot;
            _recoveryRequiresOverwrite = false;
        }
    }

    /// <summary>Applies the same byte limit to encoded preferences and disk input.</summary>
    /// <param name="length">UTF-8 length.</param>
    /// <exception cref="IOException">The revision cannot be read at startup.</exception>
    private static void RequireBounded(long length)
    {
        if (length > MaximumBytes)
        {
            throw new IOException("settings: file exceeds the 1 MiB limit.");
        }
    }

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

        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 1);
        var length = stream.Length;
        RequireBounded(length);
        var bytes = new byte[(int)length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    /// <summary>Acquires a stable sibling handle across replacements. Process exit releases ownership.</summary>
    /// <returns>An exclusive handle held through publication and local revision update.</returns>
    /// <exception cref="IOException">The reservation could not be opened.</exception>
    private SafeFileHandle ReserveWriter()
    {
        try
        {
            return File.OpenHandle($"{Path}.lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException error)
        {
            throw new IOException("Settings could not be locked. Check folder access or retry after the other writer finishes.", error);
        }
    }

    /// <summary>Checks the original on-disk revision while holding the writer reservation.</summary>
    /// <exception cref="SettingsConflictException">The original bytes changed or the file appeared or disappeared.</exception>
    private void VerifyRevision()
    {
        const int BlockSize = 4096;
        if (File.Exists(Path) != (_loadedBytes is not null))
        {
            throw new SettingsConflictException();
        }

        if (_loadedBytes is null)
        {
            return;
        }

        using var stream = new FileStream(Path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 1);
        RequireBounded(stream.Length);
        if (stream.Length != _loadedBytes.Length)
        {
            throw new SettingsConflictException();
        }

        Span<byte> block = stackalloc byte[BlockSize];
        var remaining = _loadedBytes.AsSpan();
        while (!remaining.IsEmpty)
        {
            var count = Math.Min(remaining.Length, block.Length);
            stream.ReadExactly(block[..count]);
            if (!block[..count].SequenceEqual(remaining[..count]))
            {
                throw new SettingsConflictException();
            }

            remaining = remaining[count..];
        }
    }

    /// <summary>Flushes a private file before the final revision check and atomic publication.</summary>
    /// <param name="directory">Settings directory.</param>
    /// <param name="bytes">Validated revision.</param>
    /// <param name="overwrite">Explicit approval to replace external edits.</param>
    /// <exception cref="SettingsConflictException">Another revision appeared before publication.</exception>
    private void Publish(string directory, byte[] bytes, bool overwrite)
    {
        var temporary = System.IO.Path.Combine(directory, $".{System.IO.Path.GetFileName(Path)}.{Guid.NewGuid():N}.tmp");
        var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1);
        try
        {
            using (stream)
            {
                stream.Write(bytes);
                stream.Flush(true);
            }

            if (!overwrite)
            {
                VerifyRevision();
            }

            if (overwrite ? File.Exists(Path) : _loadedBytes is not null)
            {
                // An unreadable primary must never displace the fallback that started the desktop.
                var displaced = _recoveryRequiresOverwrite ? $"{Path}.replaced.{Guid.NewGuid():N}" : $"{Path}.bak";
                File.Replace(temporary, Path, displaced);
            }
            else
            {
                File.Move(temporary, Path);
            }
        }
        catch
        {
            File.Delete(temporary);
            throw;
        }
    }

    /// <summary>Reads the primary file revision.</summary>
    /// <returns>The bytes or null for a missing file.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private byte[]? ReadBytes() => ReadBytes(Path);
}
