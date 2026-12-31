// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using Microsoft.Win32;

namespace VeyloraRx;

/// <summary>Finds registered sync roots using local metadata only.</summary>
internal static class OneDriveFolders
{
    /// <summary>Per-user OneDrive account registrations.</summary>
    internal const string AccountsKey = @"Software\Microsoft\OneDrive\Accounts";

    /// <summary>Per-user additional sync registrations.</summary>
    internal const string ProvidersKey = @"Software\SyncEngines\Providers\OneDrive";

    /// <summary>Additional library ordering.</summary>
    private const int LibraryOrder = 2;

    /// <summary>Unclassified fallback ordering.</summary>
    private const int FallbackOrder = 3;

    /// <summary>Discovers available account roots without enumerating their contents.</summary>
    /// <returns>Distinct browse locations.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Tile[] Discover()
    {
        const string Policy = @"Software\Policies\Microsoft\Windows\WorkFolders";

        // A long-running shell's inherited environment survives unlinking an account.
        var roots = Discover(static name => Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.User), SubKeys, Value, Directory.Exists);
        var configured = Safe(static () => Value(Policy, "LocalFolderPath"), null);
        return WithWorkFolders(roots, configured, Directory.Exists);
    }

    /// <summary>Discovers roots through injectable local metadata operations.</summary>
    /// <param name="environment">Environment lookup.</param>
    /// <param name="children">Registry child names.</param>
    /// <param name="value">Registry string lookup.</param>
    /// <param name="exists">Directory metadata check.</param>
    /// <returns>Distinct, ordered browse locations.</returns>
    internal static Tile[] Discover(Func<string, string?> environment, Func<string, string[]> children, Func<string, string, string?> value, Func<string, bool> exists)
    {
        var roots = new List<(int Order, string Path)>();
        Add(0, Safe(() => environment("OneDriveConsumer"), null));
        Add(1, Safe(() => environment("OneDriveCommercial"), null));
        foreach (var account in Safe(() => children(AccountsKey), []))
        {
            var order = account.Equals("Personal", StringComparison.OrdinalIgnoreCase) ? 0 : 1;
            Add(order, Safe(() => value($"{AccountsKey}\\{account}", "UserFolder"), null));
        }

        Add(LibraryOrder, Safe(() => value(ProvidersKey, "MountPoint"), null));
        foreach (var provider in Safe(() => children(ProvidersKey), []))
        {
            Add(LibraryOrder, Safe(() => value($"{ProvidersKey}\\{provider}", "MountPoint"), null));
        }

        // The generic variable is a fallback: it can refer to either account type.
        Add(FallbackOrder, Safe(() => environment("OneDrive"), null));
        roots.Sort(static (left, right) =>
        {
            var order = left.Order.CompareTo(right.Order);
            return order == 0 ? StringComparer.OrdinalIgnoreCase.Compare(left.Path, right.Path) : order;
        });
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var tiles = new List<Tile>();
        var labels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var root in roots)
        {
            if (!seen.Add(root.Path))
            {
                continue;
            }

            var label = Path.GetFileName(root.Path);
            if (label.Length == 0)
            {
                label = root.Path;
            }

            // Two libraries can have the same leaf name, even on the same drive.
            if (!labels.Add(label))
            {
                label = $"{label} ({Path.GetDirectoryName(root.Path)})";
            }

            tiles.Add(new(label, "browse", root.Path) { Metadata = root.Path });
        }

        return [.. tiles];

        void Add(int order, string? path) => AddRoot(roots, order, path, exists);
    }

    /// <summary>Includes the policy-selected or default Work Folders directory when available.</summary>
    /// <param name="roots">Registered accounts.</param>
    /// <param name="path">Configured sync root.</param>
    /// <param name="exists">Metadata-only directory lookup.</param>
    /// <returns>Distinct local roots.</returns>
    internal static Tile[] WithWorkFolders(Tile[] roots, string? path, Func<string, bool> exists)
    {
        var expanded = path is null
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile, Environment.SpecialFolderOption.DoNotVerify), "Work Folders")
            : Environment.ExpandEnvironmentVariables(path);
        if (!Path.IsPathFullyQualified(expanded) || expanded.StartsWith('\\') || !exists(expanded))
        {
            return roots;
        }

        var location = Path.TrimEndingDirectorySeparator(Path.GetFullPath(expanded));
        foreach (var root in roots)
        {
            if (string.Equals(root.Target, location, StringComparison.OrdinalIgnoreCase))
            {
                return roots;
            }
        }

        return [.. roots, new Tile("Work Folders", "browse", location)];
    }

    /// <summary>Validates one local root using directory metadata.</summary>
    /// <param name="roots">Collected roots.</param>
    /// <param name="order">Account ordering.</param>
    /// <param name="path">Candidate path.</param>
    /// <param name="exists">Directory metadata check.</param>
    internal static void AddRoot(List<(int Order, string Path)> roots, int order, string? path, Func<string, bool> exists)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        _ = Safe(
            () =>
            {
                // Exclude UNC and device paths to keep discovery local and bounded.
                if (path.Length < 3 || !char.IsAsciiLetter(path[0]) || path[1] != ':' || (path[2] != '\\' && path[2] != '/'))
                {
                    return false;
                }

                var normalized = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
                if (exists(normalized))
                {
                    roots.Add((order, normalized));
                }

                return true;
            },
            false);
    }

    /// <summary>Reads immediate registry children without traversing sync folders.</summary>
    /// <param name="path">Relative current-user key.</param>
    /// <returns>Registered child names.</returns>
    internal static string[] SubKeys(string path)
    {
        using var key = Registry.CurrentUser.OpenSubKey(path);
        return key?.GetSubKeyNames() ?? [];
    }

    /// <summary>Reads one registry string.</summary>
    /// <param name="path">Relative current-user key.</param>
    /// <param name="name">Value name.</param>
    /// <returns>Registered path.</returns>
    internal static string? Value(string path, string name)
    {
        using var key = Registry.CurrentUser.OpenSubKey(path);
        return key?.GetValue(name) as string;
    }

    /// <summary>Isolates unavailable metadata sources.</summary>
    /// <typeparam name="T">Metadata result.</typeparam>
    /// <param name="read">Local operation.</param>
    /// <param name="fallback">Unavailable result.</param>
    /// <returns>Metadata or fallback.</returns>
    internal static T Safe<T>(Func<T> read, T fallback)
    {
        try
        {
            return read();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or NotSupportedException)
        {
            return fallback;
        }
    }
}
