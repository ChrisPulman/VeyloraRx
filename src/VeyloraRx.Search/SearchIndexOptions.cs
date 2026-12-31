// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace VeyloraRx.Search;

/// <summary>Controls bounded, local discovery. Empty root lists disable the corresponding source.</summary>
[System.Diagnostics.DebuggerDisplay("SearchIndexOptions: {ApplicationRoots}")]
public sealed class SearchIndexOptions
{
    /// <summary>Gets application roots. Links launch through the Windows shell without resolving COM objects.</summary>
    public IReadOnlyList<string> ApplicationRoots
    {
        get => field ??=
        [
            Environment.GetFolderPath(Environment.SpecialFolder.Programs),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
        ];

        init;
    }

    /// <summary>Gets file roots; discovery never follows reparse points.</summary>
    public IReadOnlyList<string> FileRoots
    {
        get => field ??=
        [
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"),
        ];

        init;
    }

    /// <summary>Gets the installed app source queried on initial build, provider changes and explicit repair.</summary>
    public Func<CancellationToken, IReadOnlyList<SearchResult>>? InstalledApplications { get; init; }

    /// <summary>Gets optional application records, including shell:AppsFolder targets from an external inventory.</summary>
    public IReadOnlyList<SearchResult> AdditionalApplications { get; init; } = [];

    /// <summary>Gets the total discovered entry limit.</summary>
    public int MaxFiles { get; init; } = 200_000;

    /// <summary>Gets the inventory memory budget, including UTF-16 names, targets and cached ranking data.</summary>
    public long MaxInventoryBytes { get; init; } = 134_217_728;

    /// <summary>Gets the maximum traversal depth below a root.</summary>
    public int MaxDepth { get; init; } = 24;
}
