// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace VeyloraRx.Search.Tests;

/// <summary>Materializes and compares scanner output without LINQ iterator allocations.</summary>
internal static class DriveScanTestExtensions
{
    /// <summary>Extension members for <c>IEnumerable&lt;string&gt;</c>.</summary>
    /// <param name="source">The scanner stream.</param>
    extension(IEnumerable<string> source)
    {
        /// <summary>Collects all scanner paths.</summary>
        /// <returns>The emitted paths.</returns>
        internal string[] Collect()
        {
            var result = new List<string>();
            foreach (var entry in source)
            {
                result.Add(entry);
            }

            return [.. result];
        }

        /// <summary>Sorts paths for an order-independent comparison.</summary>
        /// <returns>The sorted paths.</returns>
        internal string[] Sorted()
        {
            var result = source.Collect();
            Array.Sort(result, StringComparer.Ordinal);
            return result;
        }

        /// <summary>Checks whether a scanner emits any result and releases its handle immediately.</summary>
        /// <returns>Whether an entry was emitted.</returns>
        internal bool HasEntry()
        {
            using var enumerator = source.GetEnumerator();
            return enumerator.MoveNext();
        }

        /// <summary>Reads a single result and releases the traversal immediately.</summary>
        /// <returns>The first emitted path, or null for an empty stream.</returns>
        internal string? FirstEntry()
        {
            using var enumerator = source.GetEnumerator();
            return enumerator.MoveNext() ? enumerator.Current : null;
        }

        /// <summary>Compares the emitted paths with a fixed expected sequence.</summary>
        /// <param name="expected">The expected paths.</param>
        /// <returns>Whether both sequences contain the same paths in the same order.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal bool Matches(string[] expected) =>
            source.Collect().AsSpan().SequenceEqual(expected);
    }
}
