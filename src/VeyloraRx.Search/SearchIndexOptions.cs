// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Runtime.InteropServices;

namespace VeyloraRx.Search;

/// <summary>Controls bounded, local discovery. Empty root lists disable the corresponding source.</summary>
[System.Diagnostics.DebuggerDisplay("SearchIndexOptions: {ApplicationRoots}")]
public sealed partial class SearchIndexOptions
{
    /// <summary>Windows per-user Downloads folder identifier.</summary>
    private static readonly Guid DownloadsId = new("374DE290-123F-4565-9164-39C4925E467B");

    /// <summary>Gets the current Downloads location without probing the folder or creating it.</summary>
    public static string DownloadsPath => KnownFolder(DownloadsId);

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
            DownloadsPath,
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

    /// <summary>Resolves a redirected folder and releases the shell buffer on every result.</summary>
    /// <param name="id">Registered Windows known folder.</param>
    /// <returns>The configured location or an empty string if unavailable.</returns>
    internal static string KnownFolder(Guid id)
    {
        const uint DoNotVerify = 0x4000;
        var result = SHGetKnownFolderPath(in id, DoNotVerify, 0, out var path);
        try
        {
            return result < 0 ? string.Empty : Marshal.PtrToStringUni(path)!;
        }
        finally
        {
            Marshal.FreeCoTaskMem(path);
        }
    }

    /// <summary>Reads a known folder path for the calling user.</summary>
    /// <param name="id">Known folder identifier.</param>
    /// <param name="flags">Resolution options.</param>
    /// <param name="token">Current user when zero.</param>
    /// <param name="path">Caller-owned UTF-16 result.</param>
    /// <returns>Shell HRESULT.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("shell32.dll")]
    private static partial int SHGetKnownFolderPath(in Guid id, uint flags, nint token, out nint path);
}
