// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Buffers.Text;
using System.Collections.ObjectModel;
using System.Diagnostics;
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

    /// <summary>Matches the original line format without a byte-order mark.</summary>
    private static readonly byte[] LineEnding = StrictUtf8.GetBytes(Environment.NewLine);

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
        if (IndexOf(_items, item) >= 0)
        {
            return false;
        }

        _ = _items.EnsureCapacity(_items.Count + 1);
        if (_storagePath is not null)
        {
            var updated = new List<string>(_items.Count + 1);
            updated.AddRange(_items);
            updated.Add(item);
            Save(updated);
        }

        _items.Add(item);
        return true;
    }

    /// <summary>Commits a drop in insertion order without publishing partial results.</summary>
    /// <param name="paths">References supplied by the drop source.</param>
    /// <returns>The number of new references.</returns>
    public int AddRange(ReadOnlySpan<string> paths)
    {
        if (paths.Length == 1)
        {
            return Add(paths[0]) ? 1 : 0;
        }

        List<string>? candidate = null;
        foreach (var path in paths)
        {
            var item = Path.GetFullPath(path);
            if (IndexOf(candidate ?? _items, item) >= 0)
            {
                continue;
            }

            candidate ??= [with(_items.Count + Math.Min(MaximumItems, paths.Length)), .. _items];
            candidate.Add(item);
            ValidateCount(candidate.Count);
        }

        if (candidate is null)
        {
            return 0;
        }

        var count = candidate.Count - _items.Count;
        _ = _items.EnsureCapacity(candidate.Count);
        Save(candidate);
        for (var index = _items.Count; index < candidate.Count; index++)
        {
            _items.Add(candidate[index]);
        }

        return count;
    }

    /// <summary>Removes a reference without deleting its target.</summary>
    /// <param name="path">The file or folder path.</param>
    /// <returns>True when a reference was removed.</returns>
    public bool Remove(string path)
    {
        var item = Path.GetFullPath(path);
        var index = IndexOf(_items, item);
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

    /// <summary>Finds a reference without capturing a predicate.</summary>
    /// <param name="items">The candidate or committed paths.</param>
    /// <param name="item">The path.</param>
    /// <returns>The index, or -1.</returns>
    private static int IndexOf(List<string> items, string item)
    {
        for (var index = 0; index < items.Count; index++)
        {
            if (StringComparer.OrdinalIgnoreCase.Equals(items[index], item))
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>Writes one snapshot using a single reusable record buffer.</summary>
    /// <param name="path">The temporary file.</param>
    /// <param name="items">The candidate references.</param>
    /// <param name="capacity">The largest encoded record size.</param>
    private static void WriteSnapshot(string path, List<string> items, int capacity)
    {
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        var buffer = ArrayPool<byte>.Shared.Rent(capacity);
        try
        {
            foreach (var item in items)
            {
                var length = StrictUtf8.GetBytes(item, buffer.AsSpan());
                _ = Base64.EncodeToUtf8InPlace(buffer, length, out var written);
                stream.Write(buffer.AsSpan(0, written));
                stream.Write(LineEnding);
            }

            stream.Flush(true);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer, clearArray: true);
        }
    }

    /// <summary>Loads and validates a bounded snapshot.</summary>
    /// <param name="path">Storage path.</param>
    /// <returns>Whether the entire snapshot is valid.</returns>
    private bool Load(string path)
    {
        using var stream = File.OpenRead(path);
        var length = stream.Length;
        if (length > MaximumStorageBytes)
        {
            return false;
        }

        var bytes = new byte[(int)length];
        stream.ReadExactly(bytes);
        try
        {
            using var reader = new StringReader(StrictUtf8.GetString(bytes));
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

    /// <summary>Bounds staging before reading the rest of a large drop.</summary>
    /// <param name="count">Candidate size.</param>
    /// <exception cref="InvalidOperationException">The persistent shelf is full.</exception>
    private void ValidateCount(int count)
    {
        if (_storagePath is not null && count > MaximumItems)
        {
            throw new InvalidOperationException("The shelf has too many references to persist.");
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

        ValidateCount(items.Count);

        var capacity = 0;
        var size = 0;
        foreach (var item in items)
        {
            var encoded = Base64.GetMaxEncodedToUtf8Length(StrictUtf8.GetByteCount(item));
            capacity = Math.Max(capacity, encoded);
            size += encoded + LineEnding.Length;
            if (size > MaximumStorageBytes)
            {
                throw new InvalidOperationException("The shelf is too large to persist.");
            }
        }

        _ = Directory.CreateDirectory(Path.GetDirectoryName(_storagePath)!);
        var temporaryPath = $"{_storagePath}.{Guid.NewGuid():N}.tmp";
        try
        {
            WriteSnapshot(temporaryPath, items, capacity);
            File.Move(temporaryPath, _storagePath, true);
        }
        finally
        {
            File.Delete(temporaryPath);
        }
    }
}
