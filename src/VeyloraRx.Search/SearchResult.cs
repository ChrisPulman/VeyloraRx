// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace VeyloraRx.Search;

/// <summary>A launchable search result.</summary>
/// <param name="Title">Display name.</param>
/// <param name="Target">Absolute file path or shell application target.</param>
/// <param name="Kind">Target kind.</param>
/// <param name="Score">Query ranking score.</param>
[System.Diagnostics.DebuggerDisplay("SearchResult: {ToString(),nq}")]
public sealed record SearchResult(string Title, string Target, SearchResultKind Kind, int Score = 0);
