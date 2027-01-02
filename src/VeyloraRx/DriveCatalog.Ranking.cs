// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Search;

namespace VeyloraRx;

/// <summary>Reuses bounded temporary search storage independently of the shared index.</summary>
internal sealed partial class DriveCatalog
{
    /// <summary>Exclusive buffers for one in-flight query.</summary>
    [System.Diagnostics.DebuggerDisplay("Results = {_ranked.Count}")]
    private sealed class Ranking
    {
        /// <summary>Per-ranking-worker scratch names.</summary>
        private readonly List<string> _matches = [with(capacity: Limit + 1)];

        /// <summary>Collects live names without allocating a callback per keystroke.</summary>
        private readonly Func<string, bool> _collectLive;

        /// <summary>Reused result builder.</summary>
        private readonly List<SearchResult> _ranked = [with(capacity: Limit + 1)];

        /// <summary>Deduplicates cached and personal files.</summary>
        private readonly HashSet<string> _seen = [with(StringComparer.OrdinalIgnoreCase)];

        /// <summary>Initializes a new instance of the <see cref="Ranking"/> class.</summary>
        internal Ranking() => _collectLive = path =>
        {
            _matches.Add(path);
            return _matches.Count < Maximum;
        };

        /// <summary>Gets or sets the current caller's result budget.</summary>
        internal int Maximum { get; set; }

        /// <summary>Copies the bounded result before this worker returns its buffers.</summary>
        /// <returns>Results owned by the caller.</returns>
        internal SearchResult[] Snapshot() => [.. _ranked];

        /// <summary>Releases file references before reuse, including after cancellation.</summary>
        internal void Clear()
        {
            _matches.Clear();
            _ranked.Clear();
            _seen.Clear();
        }

        /// <summary>Ranks a literal name across live, personal and packed results.</summary>
        /// <param name="pages">Published page snapshot.</param>
        /// <param name="live">Watcher overlay.</param>
        /// <param name="term">Literal substring.</param>
        /// <param name="local">Personal files.</param>
        /// <param name="obsolete">Whether a newer query is pending.</param>
        /// <param name="token">Search lifetime.</param>
        internal void Rank(DrivePage[] pages, DriveUpdates? live, string term, IReadOnlyList<SearchResult> local, Func<bool> obsolete, CancellationToken token)
        {
            var matches = _matches;
            var results = _ranked;
            var seen = _seen;
            if (live is not null && !live.Visit(term, _collectLive, obsolete, token))
            {
                return;
            }

            foreach (var path in matches)
            {
                _ = seen.Add(path);
                results.Add(new(Path.GetFileName(path), path, SearchResultKind.File));
            }

            AddLocal(local, live);
            foreach (var page in pages)
            {
                token.ThrowIfCancellationRequested();
                if (results.Count == Maximum || obsolete())
                {
                    break;
                }

                matches.Clear();
                page.Search(term, matches, Maximum - results.Count, seen, live, token);
                foreach (var path in matches)
                {
                    results.Add(new(Path.GetFileName(path), path, SearchResultKind.File));
                }
            }
        }

        /// <summary>Evaluates live changes and indexed candidates without holding shared locks during file I/O.</summary>
        /// <param name="pages">Published page snapshot.</param>
        /// <param name="live">Watcher overlay.</param>
        /// <param name="query">Parsed predicates.</param>
        /// <param name="obsolete">Whether a newer launcher request is pending.</param>
        /// <param name="token">Search lifetime.</param>
        internal void Filter(DrivePage[] pages, DriveUpdates? live, FileQuery query, Func<bool> obsolete, CancellationToken token)
        {
            var results = _ranked;
            var seen = _seen;
            if (live is not null)
            {
                live.TrackWrites();
                if (!live.Visit(query.Name, path => Accept(path, path), obsolete, token))
                {
                    results.Clear();
                    return;
                }
            }

            Func<ReadOnlySpan<char>, string?, bool> accept = Accept;
            Func<ReadOnlySpan<char>, ReadOnlySpan<char>, bool> visit = (directory, name) => VisitCandidate(directory, name, live, accept);
            foreach (var page in pages)
            {
                token.ThrowIfCancellationRequested();
                if (results.Count == Maximum || obsolete())
                {
                    break;
                }

                page.Visit(query.Name, visit, token);
            }

            bool Accept(ReadOnlySpan<char> candidate, string? existing)
            {
                token.ThrowIfCancellationRequested();
                if (obsolete())
                {
                    return false;
                }

                if (!query.MatchesPath(candidate) || seen.GetAlternateLookup<ReadOnlySpan<char>>().Contains(candidate))
                {
                    return true;
                }

                var path = existing ?? new string(candidate);
                if (query.MatchesData(path, null, obsolete, token))
                {
                    _ = seen.Add(path);
                    results.Add(new(Path.GetFileName(path), path, SearchResultKind.File));
                }

                return results.Count < Maximum;
            }
        }

        /// <summary>Fills unused positions from the personal ranking.</summary>
        /// <param name="local">Ranked matches.</param>
        /// <param name="live">Pending changes.</param>
        private void AddLocal(IReadOnlyList<SearchResult> local, DriveUpdates? live)
        {
            for (var i = 0; i < local.Count && _ranked.Count < Maximum; i++)
            {
                var item = local[i];
                if (live?.Contains(item.Target) != true && _seen.Add(item.Target))
                {
                    _ranked.Add(item);
                }
            }
        }
    }
}
