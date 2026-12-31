// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;

namespace VeyloraRx.Shelf;

/// <summary>Stores references to files and folders without owning their contents.</summary>
[DebuggerDisplay("Count = {Items.Count}")]
public sealed class FileShelf
{
    /// <summary>Maximum persisted size in bytes.</summary>
    public static readonly int MaximumStorageBytes = 1024 * 1024;

    /// <summary>Maximum number of persisted references.</summary>
    public static readonly int MaximumItems = 4096;

    /// <summary>Strict path encoding.</summary>
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    /// <summary>Optional storage path.</summary>
    private readonly string? _storagePath;

    /// <summary>Ordered references.</summary>
    private readonly List<string> _items = [];

    /// <summary>Read-only reference view.</summary>
    private readonly ReadOnlyCollection<string> _view;

    /// <summary>Initializes a new instance of the <see cref="FileShelf"/> class in memory.</summary>
    public FileShelf()
        : this(null)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="FileShelf"/> class with optional persistence.</summary>
    /// <param name="path">The storage file, or null for an in-memory shelf.</param>
    public FileShelf(string? path)
    {
        _view = _items.AsReadOnly();
        _storagePath = path is null ? null : Path.GetFullPath(path);
        if (_storagePath is not null && File.Exists(_storagePath))
        {
            HasInvalidStorage = !Load(_storagePath);
        }
    }

    /// <summary>Gets whether persisted data was invalid. Writes are blocked to preserve it.</summary>
    public bool HasInvalidStorage { get; }

    /// <summary>Gets a read-only view of the stored paths, in insertion order.</summary>
    public IReadOnlyList<string> Items => _view;

    /// <summary>Adds a file or folder reference. The target need not currently exist.</summary>
    /// <param name="path">The file or folder path.</param>
    /// <returns>True when a new reference was added.</returns>
    public bool Add(string path)
    {
        var item = Path.GetFullPath(path);
        if (IndexOf(item) >= 0)
        {
            return false;
        }

        var updated = new List<string>(_items) { item };
        Save(updated);
        _items.Add(item);
        return true;
    }

    /// <summary>Removes a reference without deleting its target.</summary>
    /// <param name="path">The file or folder path.</param>
    /// <returns>True when a reference was removed.</returns>
    public bool Remove(string path)
    {
        var item = Path.GetFullPath(path);
        var index = IndexOf(item);
        if (index < 0)
        {
            return false;
        }

        var updated = new List<string>(_items);
        updated.RemoveAt(index);
        Save(updated);
        _items.RemoveAt(index);
        return true;
    }

    /// <summary>Removes every reference without deleting any target.</summary>
    public void Clear()
    {
        Save([]);
        _items.Clear();
    }

    /// <summary>Reads at most one byte beyond the persistence limit.</summary>
    /// <param name="path">Storage path.</param>
    /// <returns>The buffer and number of bytes read.</returns>
    private static (byte[] Bytes, int Length) ReadBounded(string path)
    {
        using var stream = File.OpenRead(path);
        var bytes = new byte[MaximumStorageBytes + 1];
        var length = 0;
        while (length < bytes.Length)
        {
            var read = stream.Read(bytes, length, bytes.Length - length);
            if (read == 0)
            {
                break;
            }

            length += read;
        }

        return (bytes, length);
    }

    /// <summary>Finds a reference.</summary>
    /// <param name="item">The path.</param>
    /// <returns>The index, or -1.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int IndexOf(string item) => _items.FindIndex(value => StringComparer.OrdinalIgnoreCase.Equals(value, item));

    /// <summary>Loads and validates a bounded snapshot.</summary>
    /// <param name="path">Storage path.</param>
    /// <returns>Whether the entire snapshot is valid.</returns>
    private bool Load(string path)
    {
        var (bytes, length) = ReadBounded(path);
        if (length > MaximumStorageBytes)
        {
            return false;
        }

        try
        {
            using var reader = new StringReader(StrictUtf8.GetString(bytes, 0, length));
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var loaded = new List<string>();
            var records = 0;
            while (reader.ReadLine() is { } line)
            {
                records++;
                if (records > MaximumItems)
                {
                    return false;
                }

                var item = StrictUtf8.GetString(Convert.FromBase64String(line));
                if (!Path.IsPathFullyQualified(item) || item.Contains('\0'))
                {
                    return false;
                }

                item = Path.GetFullPath(item);
                if (seen.Add(item))
                {
                    loaded.Add(item);
                }
            }

            _items.AddRange(loaded);
            return true;
        }
        catch (Exception exception) when (exception is FormatException or ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    /// <summary>Persists a candidate before changing the in-memory view.</summary>
    /// <param name="items">Candidate references.</param>
    /// <exception cref="InvalidOperationException">Storage is invalid or the candidate exceeds a limit.</exception>
    private void Save(List<string> items)
    {
        if (_storagePath is null)
        {
            return;
        }

        if (HasInvalidStorage)
        {
            throw new InvalidOperationException("Shelf storage is invalid and has been preserved. Move or repair it before saving.");
        }

        if (items.Count > MaximumItems)
        {
            throw new InvalidOperationException("The shelf has too many references to persist.");
        }

        var lines = new string[items.Count];
        var size = 0;
        for (var index = 0; index < items.Count; index++)
        {
            lines[index] = Convert.ToBase64String(StrictUtf8.GetBytes(items[index]));
            size += lines[index].Length + Environment.NewLine.Length;
            if (size > MaximumStorageBytes)
            {
                throw new InvalidOperationException("The shelf is too large to persist.");
            }
        }

        _ = Directory.CreateDirectory(Path.GetDirectoryName(_storagePath)!);
        var temporaryPath = $"{_storagePath}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllLines(temporaryPath, lines);
            File.Move(temporaryPath, _storagePath, true);
        }
        finally
        {
            File.Delete(temporaryPath);
        }
    }
}
