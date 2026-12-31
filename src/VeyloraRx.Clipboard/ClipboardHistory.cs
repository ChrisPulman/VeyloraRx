// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace VeyloraRx.Clipboard;

/// <summary>An optional bounded in-memory clipboard history. Access from the host message thread.</summary>
[DebuggerDisplay("Count={_entries.Count} Capacity={_capacity}")]
public sealed class ClipboardHistory
{
    /// <summary>The default capacity.</summary>
    private const int DefaultCapacity = 50;

    /// <summary>The retained entries.</summary>
    private readonly List<ClipboardEntry> _entries = [];

    /// <summary>The maximum retained entry count.</summary>
    private readonly int _capacity;

    /// <summary>The privacy-aware reader.</summary>
    private readonly Func<nint, string?> _read;

    /// <summary>The cached read-only live view.</summary>
    private readonly ReadOnlyCollection<ClipboardEntry> _view;

    /// <summary>Invalidates in-flight reads when owner-thread callbacks reenter history.</summary>
    private long _revision;

    /// <summary>Whether session monitoring currently permits retention.</summary>
    private bool _sessionAvailable;

    /// <summary>Initializes a new instance of the <see cref="ClipboardHistory"/> class.</summary>
    public ClipboardHistory()
        : this(DefaultCapacity)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="ClipboardHistory"/> class.</summary>
    /// <param name="capacity">Maximum number of entries, including pinned entries.</param>
    public ClipboardHistory(int capacity)
        : this(capacity, ClipboardText.ReadForHistory)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="ClipboardHistory"/> class.</summary>
    /// <param name="capacity">The maximum number of retained entries.</param>
    /// <param name="read">The producer-privacy-aware reader.</param>
    internal ClipboardHistory(int capacity, Func<nint, string?> read)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        _capacity = capacity;
        _read = read;
        _view = _entries.AsReadOnly();
    }

    /// <summary>Gets a read-only live view, newest first, without allocating a wrapper on each access.</summary>
    public IReadOnlyList<ClipboardEntry> Items => _view;

    /// <summary>Gets whether the session observer has positively confirmed an unlocked desktop.</summary>
    public bool IsSessionAvailable => _sessionAvailable;

    /// <summary>Captures a clipboard update, respecting producer privacy formats.</summary>
    /// <param name="owner">An optional reader window handle.</param>
    /// <returns>Whether an entry was added.</returns>
    public bool Capture(nint owner)
    {
        if (!_sessionAvailable)
        {
            return false;
        }

        var revision = ++_revision;
        var text = _read(owner);
        return revision == _revision && text is not null && Add(text);
    }

    /// <summary>Adds already approved text. Hosts must apply privacy checks before using this method.</summary>
    /// <param name="text">The text to retain.</param>
    /// <returns>Whether a new entry was added. All-pinned histories reject new entries.</returns>
    public bool Add(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (!_sessionAvailable || text.Length == 0 || text.Length > 524_287)
        {
            return false;
        }

        foreach (var entry in _entries)
        {
            if (string.Equals(entry.Text, text, StringComparison.Ordinal))
            {
                return false;
            }
        }

        if (_entries.Count == _capacity)
        {
            var index = _entries.FindLastIndex(static entry => !entry.IsPinned);
            if (index < 0)
            {
                return false;
            }

            _entries.RemoveAt(index);
        }

        _entries.Insert(0, new(Guid.NewGuid(), text, false));
        return true;
    }

    /// <summary>Changes an entry's pin state.</summary>
    /// <param name="id">The entry identifier.</param>
    /// <param name="pinned">The desired state.</param>
    /// <returns>Whether the entry exists.</returns>
    public bool Pin(Guid id, bool pinned)
    {
        var index = IndexOf(id);
        if (index < 0)
        {
            return false;
        }

        _entries[index] = _entries[index] with { IsPinned = pinned };
        return true;
    }

    /// <summary>Removes an entry, including pinned entries.</summary>
    /// <param name="id">The entry identifier.</param>
    /// <returns>Whether the entry was removed.</returns>
    public bool Remove(Guid id)
    {
        var index = IndexOf(id);
        if (index < 0)
        {
            return false;
        }

        _entries.RemoveAt(index);
        return true;
    }

    /// <summary>Searches text using ordinal case-insensitive matching.</summary>
    /// <param name="query">The substring to find.</param>
    /// <returns>A detached list of matching entries.</returns>
    public IReadOnlyList<ClipboardEntry> Search(string query)
    {
        ArgumentNullException.ThrowIfNull(query);
        List<ClipboardEntry>? matches = null;
        foreach (var entry in _entries)
        {
            if (entry.Text.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                (matches ??= []).Add(entry);
            }
        }

        return matches ?? (IReadOnlyList<ClipboardEntry>)Array.Empty<ClipboardEntry>();
    }

    /// <summary>Removes all entries, including pinned entries.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Clear()
    {
        _revision++;
        _entries.Clear();
    }

    /// <summary>Requires a positive native query that was not superseded by another session event.</summary>
    /// <param name="native">Registered session observer.</param>
    internal void ConfirmUnlock(ISessionNotificationNative native)
    {
        var revision = _revision;
        var unlocked = native.IsSessionUnlocked();
        if (revision == _revision)
        {
            _sessionAvailable = unlocked;
        }
    }

    /// <summary>Clears retained data and changes the session privacy gate.</summary>
    /// <param name="available">Whether monitored session access is available.</param>
    internal void SetSessionMonitoring(bool available)
    {
        Clear();
        _sessionAvailable = available;
    }

    /// <summary>Finds a retained item without allocating a predicate for each action.</summary>
    /// <param name="id">Stable item identity.</param>
    /// <returns>The current index or minus one.</returns>
    private int IndexOf(Guid id)
    {
        for (var index = 0; index < _entries.Count; index++)
        {
            if (_entries[index].Id == id)
            {
                return index;
            }
        }

        return -1;
    }
}
