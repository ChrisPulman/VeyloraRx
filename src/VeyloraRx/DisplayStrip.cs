// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Layout;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx;

/// <summary>Owns the lifetime and work-area reservations of one display's bar and dock.</summary>
[System.Diagnostics.DebuggerDisplay("{Monitor.Name}")]
internal sealed class DisplayStrip : IDisposable
{
    /// <summary>Defines the capacity.</summary>
    internal const int Capacity = 12;

    /// <summary>Tracks the header.</summary>
    private readonly OwnedWindow _header;

    /// <summary>Tracks the footer.</summary>
    private readonly OwnedWindow _footer;

    /// <summary>Tracks the disposed.</summary>
    private int _disposed;

    /// <summary>Initializes a new instance of the <see cref="DisplayStrip"/> class.</summary>
    /// <param name="header">Bar window.</param>
    /// <param name="footer">Dock window.</param>
    /// <param name="monitor">Target display.</param>
    /// <param name="theme">Selected palette.</param>
    internal DisplayStrip(OwnedWindow header, OwnedWindow footer, in DisplayMonitor monitor, string theme)
    {
        _header = header;
        _footer = footer;
        Monitor = monitor;
        Colors = new(theme, monitor.Dpi);
    }

    /// <summary>Gets the monitor.</summary>
    internal DisplayMonitor Monitor { get; private set; }

    /// <summary>Gets the colors.</summary>
    internal Palette Colors { get; private set; }

    /// <summary>Gets the header.</summary>
    internal nint Header => _header.Window;

    /// <summary>Gets the footer.</summary>
    internal nint Footer => _footer.Window;

    /// <summary>Gets the buttons.</summary>
    internal nint[] Buttons { get; } = new nint[Capacity];

    /// <summary>Gets the tasks.</summary>
    internal DockEntry[] Tasks { get; } = new DockEntry[Capacity];

    /// <summary>Gets or sets the upper.</summary>
    internal AppBarReservation? Upper { get; set; }

    /// <summary>Gets or sets the lower.</summary>
    internal AppBarReservation? Lower { get; set; }

    /// <summary>Gets or sets the slots.</summary>
    internal int Slots { get; set; }

    /// <summary>Gets or sets the fullscreen.</summary>
    internal bool Fullscreen { get; set; }

    /// <summary>Gets or sets whether the dock is reduced to its pointer target.</summary>
    internal bool Collapsed { get; set; }

    /// <summary>Gets or sets the visible edge or expanded dock in screen coordinates.</summary>
    internal NativeRect DockBounds { get; set; }

    /// <summary>Gets or sets the number of extra windows on this monitor.</summary>
    internal int Overflow { get; set; }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        try
        {
            ReportFailures(Release(null));
        }
        finally
        {
            _footer.Dispose();
            _header.Dispose();
            Colors.Dispose();
        }
    }

    /// <summary>Reports removal errors after every edge has been attempted.</summary>
    /// <param name="failures">Collected errors, if any.</param>
    /// <exception cref="AggregateException">At least one removal failed.</exception>
    internal static void ReportFailures(List<Exception>? failures)
    {
        if (failures is not null)
        {
            throw new AggregateException(failures);
        }
    }

    /// <summary>Replaces the palette after a monitor or theme change.</summary>
    /// <param name="monitor">The monitor.</param>
    /// <param name="theme">The theme.</param>
    internal void Reset(in DisplayMonitor monitor, string theme)
    {
        Monitor = monitor;
        using var prior = Colors;
        Colors = new(theme, monitor.Dpi);
        Fullscreen = false;
    }

    /// <summary>Applies a visibility mode to the bar and dock together.</summary>
    /// <param name="mode">The mode.</param>
    internal void Show(int mode)
    {
        _ = ShowWindow(Header, mode);
        _ = ShowWindow(Footer, mode);
    }

    /// <summary>Releases the negotiated appbar reservations.</summary>
    /// <param name="failures">Earlier removal errors.</param>
    /// <returns>The accumulated errors, allocating only on failure.</returns>
    internal List<Exception>? Release(List<Exception>? failures)
    {
        // Native removal can deliver synchronous appbar callbacks.
        var upper = Upper;
        var lower = Lower;
        Upper = null;
        Lower = null;
        return Remove(lower, Remove(upper, failures));
    }

    /// <summary>Records one failure without preventing removal of the remaining claims.</summary>
    /// <param name="claim">Optional appbar reservation.</param>
    /// <param name="failures">Earlier failures.</param>
    /// <returns>All failures so far.</returns>
    private static List<Exception>? Remove(AppBarReservation? claim, List<Exception>? failures)
    {
        try
        {
            claim?.Dispose();
        }
        catch (Exception error)
        {
            (failures ??= []).Add(error);
        }

        return failures;
    }
}
