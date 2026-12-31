// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Search;

/// <summary>Replaces a sorted provider inventory without traversing local folders.</summary>
public sealed partial class SearchIndex
{
    /// <summary>Checks the provider namespace and combined budgets before allocating a replacement.</summary>
    /// <param name="options">Global inventory bounds and provider.</param>
    /// <param name="prefix">Namespace owned exclusively by this provider.</param>
    /// <param name="token">Session lifetime.</param>
    /// <returns>The current or merged snapshot, or null when a full repair is needed.</returns>
    internal SearchIndex? ReplaceApplications(SearchIndexOptions options, string prefix, CancellationToken token)
    {
        var inventory = new SearchIndexOptions
        {
            ApplicationRoots = [],
            FileRoots = [],
            InstalledApplications = options.InstalledApplications,
            MaxFiles = options.MaxFiles,
            MaxInventoryBytes = options.MaxInventoryBytes,
        };
        var packages = Build(inventory, token);
        var bytes = 0L;
        foreach (var entry in packages._entries)
        {
            if (!IsWithin(entry.Result.Target, prefix))
            {
                return null;
            }

            bytes += IndexBuilder.EstimateBytes(entry.Result);
        }

        var previous = 0;
        var same = true;
        foreach (var entry in _entries)
        {
            token.ThrowIfCancellationRequested();
            if (IsWithin(entry.Result.Target, prefix))
            {
                same &= previous < packages.Count && entry.Result == packages._entries[previous].Result;
                previous++;
            }
            else
            {
                bytes += IndexBuilder.EstimateBytes(entry.Result);
            }
        }

        if (same && previous == packages.Count)
        {
            return this;
        }

        var total = Count - previous + (long)packages.Count;
        return total > options.MaxFiles || bytes > options.MaxInventoryBytes
            ? null
            : MergePackages(packages._entries, prefix, (int)total, token);
    }

    /// <summary>Combines two sorted spans, copying cached signatures and folded titles directly.</summary>
    /// <param name="packages">Fresh provider entries.</param>
    /// <param name="prefix">Namespace to replace.</param>
    /// <param name="total">Exact number of retained and incoming entries.</param>
    /// <param name="token">Session lifetime.</param>
    /// <returns>The merged inventory.</returns>
    private SearchIndex MergePackages(ReadOnlySpan<Entry> packages, string prefix, int total, CancellationToken token)
    {
        var merged = new Entry[total];
        var write = 0;
        foreach (ref readonly var entry in _entries.AsSpan())
        {
            token.ThrowIfCancellationRequested();
            if (IsWithin(entry.Result.Target, prefix))
            {
                continue;
            }

            while (!packages.IsEmpty && EntryComparer.Instance.Compare(packages[0], entry) < 0)
            {
                merged[write] = packages[0];
                write++;
                packages = packages[1..];
            }

            merged[write] = entry;
            write++;
        }

        packages.CopyTo(merged.AsSpan(write));
        return new(merged);
    }
}
