// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using VeyloraRx.Windows;

namespace VeyloraRx;

/// <summary>Shares read-only drive details across file views on the desktop thread.</summary>
/// <param name="read">Worker-side volume query.</param>
/// <param name="dispatch">Desktop inbox.</param>
/// <param name="ready">Coalesced redraw notification.</param>
internal sealed class DriveStorage(Func<string, DriveSpace> read, Action<Action> dispatch, Action ready)
{
    /// <summary>Published values for the current drive discovery.</summary>
    private readonly Dictionary<string, Display> _rows = [with(StringComparer.OrdinalIgnoreCase)];

    /// <summary>At most one outstanding read per drive, including during repeated refreshes.</summary>
    private readonly HashSet<string> _pending = [with(StringComparer.OrdinalIgnoreCase)];

    /// <summary>Identifies the drive discovery that scheduled a read.</summary>
    private long _generation;

    /// <summary>A redraw has already been requested since the last demand read.</summary>
    private int _invalidated;

    /// <summary>Coalesces storage changes until a visible row requests the latest totals.</summary>
    internal void Invalidate()
    {
        if (Interlocked.Exchange(ref _invalidated, 1) != 0)
        {
            return;
        }

        Reset();
        ready();
    }

    /// <summary>Invalidates completed and in-flight totals when drive identities can change.</summary>
    internal void Reset()
    {
        _generation++;
        _rows.Clear();
    }

    /// <summary>Returns a formatted row immediately and starts missing work once.</summary>
    /// <param name="root">Visible volume root.</param>
    /// <returns>Current display text.</returns>
    internal Display Get(string root)
    {
        Volatile.Write(ref _invalidated, 0);
        if (_rows.TryGetValue(root, out var value))
        {
            return value;
        }

        if (_pending.Add(root))
        {
            Schedule(root, _generation);
        }

        return new("…", "…", "…", "Reading drive details…");
    }

    /// <summary>Formats a caller-visible byte count.</summary>
    /// <param name="value">Bytes or unavailable.</param>
    /// <returns>Binary unit label.</returns>
    private static string Size(long? value)
    {
        const long GiB = 1L << 30;
        const long TiB = 1L << 40;
        return value switch
        {
            null => "—",
            >= TiB => string.Create(CultureInfo.InvariantCulture, $"{(double)value / TiB:0.##} TiB"),
            >= GiB => string.Create(CultureInfo.InvariantCulture, $"{(double)value / GiB:0.#} GiB"),
            _ => FolderView.Bytes(value.Value),
        };
    }

    /// <summary>Reads and formats on a worker, then publishes only to the current discovery.</summary>
    /// <param name="root">Mounted volume.</param>
    /// <param name="generation">Revision at scheduling time.</param>
    private void Schedule(string root, long generation) => _ = Task.Run(() =>
    {
        DriveSpace space;
        try
        {
            space = read(root);
        }
        catch (IOException)
        {
            space = default;
        }
        catch (UnauthorizedAccessException)
        {
            space = default;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            space = default;
        }

        var free = Size(space.Free);
        var total = Size(space.Total);
        var bin = space.Items switch
        {
            null => "Unavailable",
            0 => "Empty",
            1 => $"1 item · {Size(space.Recycled)}",
            _ => $"{space.Items:N0} items · {Size(space.Recycled)}",
        };
        var display = new Display(free, total, bin, $"{free} free of {total}   ·   Recycle Bin: {bin}");
        dispatch(() =>
        {
            _ = _pending.Remove(root);
            if (generation == _generation)
            {
                _rows[root] = display;
            }

            ready();
        });
    });

    /// <summary>Preformatted columns and compact second line.</summary>
    /// <param name="Free">Free storage.</param>
    /// <param name="Total">Drive capacity.</param>
    /// <param name="Bin">Recycle Bin details.</param>
    /// <param name="Summary">Compact view label.</param>
    internal readonly record struct Display(string Free, string Total, string Bin, string Summary);
}
