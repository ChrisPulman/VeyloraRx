// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Search;
using VeyloraRx.Windows;

namespace VeyloraRx;

/// <summary>Adapts Windows package identities to the launcher's bounded search inventory.</summary>
internal static class InstalledApplications
{
    /// <summary>Discovers registered packaged applications on the indexing worker.</summary>
    /// <param name="token">Cancellation between shell items.</param>
    /// <returns>Named applications supplied by Windows.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static IReadOnlyList<SearchResult> Read(CancellationToken token) =>
        Discover(static (add, cancellation) => PackageCatalog.Read(add, cancellation), token);

    /// <summary>Keeps file and shortcut search available when AppsFolder cannot be opened.</summary>
    /// <param name="enumerate">The shell enumeration boundary.</param>
    /// <param name="token">Cancellation between shell items.</param>
    /// <returns>The available application records.</returns>
    internal static List<SearchResult> Discover(Action<Action<string, string>, CancellationToken> enumerate, CancellationToken token)
    {
        var apps = new List<SearchResult>();
        try
        {
            enumerate((title, target) => apps.Add(new(title, target, SearchResultKind.Application)), token);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            System.Diagnostics.Trace.TraceWarning("Windows application catalogue unavailable ({0})", error.HResult);
        }

        return apps;
    }

    /// <summary>Uses the package name for dormant pins and the file name for conventional targets.</summary>
    /// <param name="target">Persisted launcher target.</param>
    /// <returns>Compact pin caption.</returns>
    internal static string Caption(string target)
    {
        if (!PackageCatalog.IsTarget(target))
        {
            return Path.GetFileNameWithoutExtension(target);
        }

        var family = target.AsSpan(PackageCatalog.Prefix.Length);
        var name = family[..family.IndexOf('_')];
        return name[(name.LastIndexOf('.') + 1)..].ToString();
    }
}
