// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using ReactiveUI.Primitives.Signals;

namespace VeyloraRx.Core;

/// <summary>Owns shell navigation on the UI lane.</summary>
[DebuggerDisplay("{Page}: {Query}")]
public sealed class ShellState : IDisposable
{
    /// <summary>Stores current observable state.</summary>
    private readonly StateSignal<ShellPage> _page = new(ShellPage.Closed);

    /// <summary>Stores current observable state.</summary>
    private readonly StateSignal<string> _query = new(string.Empty);

    /// <summary>Stores current observable state.</summary>
    private readonly StateSignal<int> _selection = new(0);

    /// <summary>Gets the current surface.</summary>
    public ShellPage Page => _page.Value;

    /// <summary>Gets the search text.</summary>
    public string Query => _query.Value;

    /// <summary>Gets the selected row.</summary>
    public int SelectedIndex => _selection.Value;

    /// <summary>Gets whether a surface is open.</summary>
    public bool IsOpen => Page != ShellPage.Closed;

    /// <summary>Gets surface changes, including the current value.</summary>
    public IObservable<ShellPage> Pages => _page.Changed;

    /// <summary>Gets text changes, including the current value.</summary>
    public IObservable<string> Queries => _query.Changed;

    /// <summary>Gets selection changes, including the current value.</summary>
    public IObservable<int> Selections => _selection.Changed;

    /// <summary>Opens a surface and resets its transient input.</summary>
    /// <param name="page">Surface to open.</param>
    public void Open(ShellPage page)
    {
        SetQuery(string.Empty);
        if (Page != page)
        {
            _page.Value = page;
        }
    }

    /// <summary>Closes the surface and resets its transient input.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Close() => Open(ShellPage.Closed);

    /// <summary>Updates text and resets the selected row.</summary>
    /// <param name="query">Search text.</param>
    public void SetQuery(string query)
    {
        ArgumentNullException.ThrowIfNull(query);
        Select(0);
        if (!string.Equals(Query, query, StringComparison.Ordinal))
        {
            _query.Value = query;
        }
    }

    /// <summary>Moves the selection with wrapping; an empty list selects zero.</summary>
    /// <param name="delta">Signed row movement.</param>
    /// <param name="count">Available row count.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Move(int delta, int count) => Select(count <= 0 ? 0 : (int)(((((long)SelectedIndex + delta) % count) + count) % count));

    /// <summary>Selects a row; negative values select zero.</summary>
    /// <param name="index">Row index.</param>
    public void Select(int index)
    {
        index = Math.Max(0, index);
        if (SelectedIndex != index)
        {
            _selection.Value = index;
        }
    }

    /// <summary>Clears text first, then closes on the next invocation.</summary>
    public void Back()
    {
        if (Query.Length > 0)
        {
            SetQuery(string.Empty);
        }
        else
        {
            Close();
        }
    }

    /// <summary>Releases all signal subscriptions.</summary>
    public void Dispose()
    {
        _page.Dispose();
        _query.Dispose();
        _selection.Dispose();
    }
}
