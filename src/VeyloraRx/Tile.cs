// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx;

/// <summary>A row and its typed origin. Only the presenter creates actionable rows.</summary>
/// <param name="Title">Visible label.</param>
/// <param name="Verb">Action chosen by the presenter.</param>
/// <param name="Target">Stable identity of the underlying item.</param>
internal readonly record struct Tile(string Title, string Verb, string Target)
{
    /// <summary>Gets the provider status for a visible file.</summary>
    internal SyncMark Sync { get; init; }

    /// <summary>Gets a value indicating whether reading a file icon could recall contents.</summary>
    internal bool Remote { get; init; }

    /// <summary>Gets a value indicating whether the item is a reparse point.</summary>
    internal bool Redirected { get; init; }

    /// <summary>Gets optional file details for a visible row.</summary>
    internal string? Metadata { get; init; }

    /// <summary>Gets the live owner snapshot for a window result.</summary>
    internal Windows.WindowItem? Window { get; init; }

    /// <summary>Gets whether the preview requires a second action to remove this result.</summary>
    internal bool ConfirmRemoval { get; init; }

    /// <summary>Gets a value indicating whether the compositor owns the illustration area.</summary>
    internal bool HasPreview { get; init; }

    /// <summary>Gets the placement depicted by a snap result.</summary>
    internal Windows.SnapZone Zone { get; init; }

    /// <summary>Gets a view of recent readings owned by the UI thread.</summary>
    internal ReadOnlyMemory<char> Chart { get; init; }
}
