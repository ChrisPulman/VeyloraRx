// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace VeyloraRx.Search;

/// <summary>Builds one bounded generation from local paths.</summary>
/// <param name="options">Discovery configuration.</param>
/// <param name="fileSystem">Volatile filesystem adapter.</param>
/// <param name="cancellationToken">Cancellation.</param>
/// <param name="superseded">Whether a newer inventory request made this scan obsolete.</param>
[System.Diagnostics.DebuggerDisplay("Entries = {_found.Count}")]
internal sealed class IndexBuilder(SearchIndexOptions options, IIndexFileSystem fileSystem, CancellationToken cancellationToken, Func<bool>? superseded = null)
{
    /// <summary>Unique result identities.</summary>
    private readonly HashSet<string> _identities = [with(StringComparer.OrdinalIgnoreCase)];

    /// <summary>Discovered entries.</summary>
    private readonly List<SearchResult> _found = [];

    /// <summary>Accounted inventory bytes.</summary>
    private long _bytes;

    /// <summary>Stops caller cancellation or an obsolete generation.</summary>
    /// <param name="superseded">Whether discovery is obsolete.</param>
    /// <param name="cancellationToken">Caller cancellation.</param>
    /// <exception cref="OperationCanceledException">The caller canceled or discovery was superseded.</exception>
    internal static void CheckCancellation(Func<bool>? superseded, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (superseded is not null && superseded())
        {
            throw new OperationCanceledException("Inventory discovery was superseded.");
        }
    }

    /// <summary>Gets the conservative retained size of one entry.</summary>
    /// <param name="result">Inventory record.</param>
    /// <returns>Estimated managed bytes including ranking caches and collection overhead.</returns>
    internal static long EstimateBytes(SearchResult result)
    {
        const long EntryOverhead = 256;
        const long TitleBytes = 4;
        return EntryOverhead + (TitleBytes * result.Title.Length) + (sizeof(char) * (long)result.Target.Length);
    }

    /// <summary>Retains unchanged inventory records before discovering replacements.</summary>
    /// <param name="result">Unchanged record.</param>
    internal void Retain(SearchResult result)
    {
        CheckCancellation();
        Add(result);
    }

    /// <summary>Builds the generation.</summary>
    /// <returns>Unique targets.</returns>
    internal SearchResult[] Build()
    {
        AddApplications(options.AdditionalApplications);
        if (options.InstalledApplications is { } discover)
        {
            CheckCancellation();
            AddApplications(discover(cancellationToken));
        }

        AddRoots(options.ApplicationRoots, true);
        AddRoots(options.FileRoots, false);
        CheckCancellation();
        return [.. _found];
    }

    /// <summary>Identifies shell-launchable application files.</summary>
    /// <param name="path">Candidate file.</param>
    /// <returns>Whether the file is an application.</returns>
    private static bool IsApplication(string path)
    {
        var extension = Path.GetExtension(path);
        return extension.Equals(".lnk", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".exe", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".appref-ms", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Stops caller cancellation or an obsolete inventory generation at traversal boundaries.</summary>
    /// <exception cref="OperationCanceledException">The caller canceled or the scan was superseded.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void CheckCancellation() => CheckCancellation(superseded, cancellationToken);

    /// <summary>Applies the same count, byte and deduplication rules to each application source.</summary>
    /// <param name="applications">Supplied applications for this generation.</param>
    private void AddApplications(IReadOnlyList<SearchResult> applications)
    {
        foreach (var app in applications)
        {
            CheckCancellation();
            if (_found.Count >= options.MaxFiles)
            {
                break;
            }

            Add(app is { Kind: SearchResultKind.Application, Score: 0 } ? app : app with { Kind = SearchResultKind.Application, Score = 0 });
        }
    }

    /// <summary>Adds a unique target within the quota.</summary>
    /// <param name="result">Candidate.</param>
    private void Add(SearchResult result)
    {
        if (_found.Count >= options.MaxFiles || string.IsNullOrWhiteSpace(result.Title)
            || string.IsNullOrWhiteSpace(result.Target)
            || EstimateBytes(result) > options.MaxInventoryBytes - _bytes || !_identities.Add(result.Target))
        {
            return;
        }

        _found.Add(result);
        _bytes += EstimateBytes(result);
    }

    /// <summary>Visits configured roots.</summary>
    /// <param name="roots">Root paths.</param>
    /// <param name="apps">Whether to accept application files only.</param>
    private void AddRoots(IReadOnlyList<string> roots, bool apps)
    {
        foreach (var root in roots)
        {
            CheckCancellation();
            if (!string.IsNullOrWhiteSpace(root) && Directory.Exists(root))
            {
                VisitRoot(Path.GetFullPath(root), apps);
            }
        }
    }

    /// <summary>Traverses a root without following links.</summary>
    /// <param name="root">Root path.</param>
    /// <param name="apps">Application filter.</param>
    private void VisitRoot(string root, bool apps)
    {
        var pending = new Stack<(string Path, int Depth)>();
        pending.Push((root, 0));
        while (pending.Count > 0 && _found.Count < options.MaxFiles)
        {
            CheckCancellation();
            var directory = pending.Pop();
            VisitDirectory(directory.Path, directory.Depth, apps, pending);
        }
    }

    /// <summary>Enumerates a single directory, tolerating unavailable files.</summary>
    /// <param name="path">Directory.</param>
    /// <param name="depth">Current depth.</param>
    /// <param name="apps">Application filter.</param>
    /// <param name="pending">Directories awaiting enumeration.</param>
    private void VisitDirectory(string path, int depth, bool apps, Stack<(string Path, int Depth)> pending)
    {
        try
        {
            if ((fileSystem.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            {
                return;
            }

            foreach (var child in fileSystem.Enumerate(path))
            {
                CheckCancellation();
                if (_found.Count >= options.MaxFiles)
                {
                    break;
                }

                VisitChild(child, depth, apps, pending);
            }
        }
        catch (IOException)
        {
            // Retry only when the caller explicitly requests a replacement generation.
        }
        catch (UnauthorizedAccessException)
        {
            // Unreadable locations are intentionally absent from this generation.
        }
    }

    /// <summary>Handles one discovered filesystem entry.</summary>
    /// <param name="path">Entry path.</param>
    /// <param name="depth">Parent depth.</param>
    /// <param name="apps">Application filter.</param>
    /// <param name="pending">Pending directories.</param>
    private void VisitChild(string path, int depth, bool apps, Stack<(string Path, int Depth)> pending)
    {
        var attributes = fileSystem.GetAttributes(path);
        if ((attributes & FileAttributes.ReparsePoint) != 0)
        {
            return;
        }

        if ((attributes & FileAttributes.Directory) != 0)
        {
            if (depth < options.MaxDepth)
            {
                pending.Push((path, depth + 1));
            }

            return;
        }

        if (!apps || IsApplication(path))
        {
            Add(new(
                apps ? Path.GetFileNameWithoutExtension(path) : Path.GetFileName(path),
                path,
                apps ? SearchResultKind.Application : SearchResultKind.File,
                0));
        }
    }
}
