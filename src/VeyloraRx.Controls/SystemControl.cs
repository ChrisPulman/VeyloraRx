// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Controls;

/// <summary>A trusted Windows command displayed by the control centre.</summary>
/// <param name="Id">The stable command identifier.</param>
/// <param name="Title">The display title.</param>
/// <param name="Target">The Windows destination or keyboard handoff.</param>
[System.Diagnostics.DebuggerDisplay("{Title} ({Id})")]
public sealed record SystemControl(string Id, string Title, string Target)
{
    /// <summary>Searches registered names and targets without building the shortcut index.</summary>
    /// <param name="query">The caller's trimmed filter.</param>
    /// <returns>Whether any field contains the filter.</returns>
    public bool MatchesMetadata(string query) =>
        Title.Contains(query, StringComparison.OrdinalIgnoreCase)
        || Id.Contains(query, StringComparison.OrdinalIgnoreCase)
        || Target.Contains(query, StringComparison.OrdinalIgnoreCase);
}
