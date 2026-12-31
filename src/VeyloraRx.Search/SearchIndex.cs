// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Buffers;
using System.Runtime.CompilerServices;
using System.Text;

namespace VeyloraRx.Search;

/// <summary>An immutable local search generation, safe for concurrent readers.</summary>
[System.Diagnostics.DebuggerDisplay("SearchIndex: {Count}")]
public sealed partial class SearchIndex
{
    /// <summary>Ranking or output limit.</summary>
    private const int MixedLimit = 24;

    /// <summary>Ranking or output limit.</summary>
    private const int FileLimit = 60;

    /// <summary>Ranking or output limit.</summary>
    private const int ApplicationBonus = 150;

    /// <summary>Ranking or output limit.</summary>
    private const int InitialsScore = 200;

    /// <summary>Ranking or output limit.</summary>
    private const int SubstringScore = 400;

    /// <summary>Ranking or output limit.</summary>
    private const int WordScore = 600;

    /// <summary>Ranking or output limit.</summary>
    private const int PrefixScore = 800;

    /// <summary>Ranking or output limit.</summary>
    private const int ExactScore = 1000;

    /// <summary>Character-signature bucket mask.</summary>
    private const int SignatureMask = 63;

    /// <summary>Number of initials cached directly in each entry.</summary>
    private const int InlineInitials = 4;

    /// <summary>Bits occupied by one UTF-16 initial.</summary>
    private const int InitialBits = 16;

    /// <summary>Immutable searchable entries.</summary>
    private readonly Entry[] _entries;

    /// <summary>Whether a normalized Unicode title exists.</summary>
    private readonly bool _hasUnicodeTitles;

    /// <summary>Initializes a new instance of the <see cref="SearchIndex"/> class.</summary>
    /// <param name="entries">Immutable entries.</param>
    private SearchIndex(Entry[] entries)
    {
        _entries = entries;
        _hasUnicodeTitles = Array.Exists(entries, static entry => entry.MatchTitle is not null);
    }

    /// <summary>Gets the number of indexed unique targets.</summary>
    public int Count => _entries.Length;

    /// <summary>Builds the default local generation.</summary>
    /// <returns>A new immutable generation.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static SearchIndex Build() => Build(new(), CancellationToken.None);

    /// <summary>Builds a configured generation.</summary>
    /// <param name="options">Discovery limits and roots.</param>
    /// <returns>A new immutable generation.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static SearchIndex Build(SearchIndexOptions options) => Build(options, CancellationToken.None);

    /// <summary>Builds a bounded generation on the calling worker.</summary>
    /// <param name="options">Discovery limits and roots.</param>
    /// <param name="cancellationToken">Cancellation.</param>
    /// <returns>A new immutable generation.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static SearchIndex Build(SearchIndexOptions? options, CancellationToken cancellationToken) => Build(options, null, cancellationToken);

    /// <summary>Builds inventory that can stop when a newer request supersedes discovery.</summary>
    /// <param name="options">Discovery options.</param>
    /// <param name="superseded">Obsolete generation check.</param>
    /// <param name="cancellationToken">Caller cancellation.</param>
    /// <returns>A complete generation.</returns>
    public static SearchIndex Build(SearchIndexOptions? options, Func<bool>? superseded, CancellationToken cancellationToken)
    {
        options ??= new SearchIndexOptions();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxFiles);
        ArgumentOutOfRangeException.ThrowIfNegative(options.MaxDepth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxInventoryBytes);
        cancellationToken.ThrowIfCancellationRequested();
        var results = new IndexBuilder(options, new IndexFileSystem(), cancellationToken, superseded).Build();
        var entries = Array.ConvertAll(results, static item => new Entry(item));
        Array.Sort(entries, EntryComparer.Instance);
        cancellationToken.ThrowIfCancellationRequested();
        return new(entries);
    }

    /// <summary>Searches for up to twenty-four mixed results.</summary>
    /// <param name="query">Committed query text.</param>
    /// <returns>Ranked results.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IReadOnlyList<SearchResult> Search(string query) => Search(query, MixedLimit, false, CancellationToken.None);

    /// <summary>Ranks exact, prefix, word, substring and initial matches using bounded top-K storage.</summary>
    /// <param name="query">Committed query.</param>
    /// <param name="maxResults">Maximum output count, capped by search mode.</param>
    /// <param name="filesOnly">Whether to filter applications.</param>
    /// <param name="cancellationToken">Cancellation.</param>
    /// <returns>Ranked results.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IReadOnlyList<SearchResult> Search(string query, int maxResults, bool filesOnly, CancellationToken cancellationToken) =>
        Search(query, maxResults, filesOnly, null, cancellationToken);

    /// <summary>Stops a superseded ranking scan without a per-query cancellation source.</summary>
    /// <param name="query">Committed query.</param>
    /// <param name="maxResults">Maximum output count.</param>
    /// <param name="filesOnly">Whether to filter applications.</param>
    /// <param name="superseded">An optional current-generation check, sampled every 256 entries.</param>
    /// <param name="cancellationToken">Lifetime cancellation.</param>
    /// <returns>Ranked results, or an empty list if a newer request replaced this one.</returns>
    public IReadOnlyList<SearchResult> Search(string query, int maxResults, bool filesOnly, Func<bool>? superseded, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentOutOfRangeException.ThrowIfNegative(maxResults);
        cancellationToken.ThrowIfCancellationRequested();
        var capacity = Math.Min(maxResults, filesOnly ? FileLimit : MixedLimit);
        if (capacity == 0)
        {
            return [];
        }

        var prepared = new PreparedQuery(query, _hasUnicodeTitles);
        Span<Candidate> storage = stackalloc Candidate[FileLimit];
        var winners = storage[..capacity];
        var count = 0;
        for (var index = 0; index < _entries.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (IsObsolete(index, superseded))
            {
                return [];
            }

            ref readonly var entry = ref _entries[index];
            if (filesOnly && entry.Result.Kind != SearchResultKind.File)
            {
                continue;
            }

            var score = Match(entry, prepared);
            if (score == 0)
            {
                continue;
            }

            var candidate = new Candidate(index, score + (entry.Result.Kind == SearchResultKind.Application ? ApplicationBonus : 0));
            count = Insert(winners, count, candidate);
            if (CanStop(winners, count, entry, prepared, filesOnly))
            {
                break;
            }
        }

        return Materialize(winners[..count]);
    }

    /// <summary>Checks a root boundary without treating sibling path prefixes as descendants.</summary>
    /// <param name="target">Candidate target.</param>
    /// <param name="root">Canonical root ending in a directory separator.</param>
    /// <returns>Whether the target belongs to the root.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool IsWithin(string target, string root) => target.StartsWith(root, StringComparison.OrdinalIgnoreCase);

    /// <summary>Replaces changed roots while preserving cached ranking data for unchanged entries.</summary>
    /// <param name="options">Replacement discovery roots and quotas.</param>
    /// <param name="roots">Roots invalidated by local changes.</param>
    /// <param name="cancellationToken">Cancellation.</param>
    /// <param name="superseded">Obsolete generation check.</param>
    /// <returns>A replacement immutable generation.</returns>
    internal SearchIndex Refresh(SearchIndexOptions options, ReadOnlySpan<string> roots, CancellationToken cancellationToken, Func<bool>? superseded = null)
    {
        var retained = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in _entries)
        {
            IndexBuilder.CheckCancellation(superseded, cancellationToken);
            var changed = false;
            foreach (var root in roots)
            {
                if (!IsWithin(entry.Result.Target, root))
                {
                    continue;
                }

                changed = true;
                break;
            }

            if (!changed)
            {
                retained.Add(entry.Result.Target, entry);
            }
        }

        var builder = new IndexBuilder(options, new IndexFileSystem(), cancellationToken, superseded);
        foreach (var entry in retained.Values)
        {
            builder.Retain(entry.Result);
        }

        var results = builder.Build();
        var entries = Array.ConvertAll(results, item => retained.TryGetValue(item.Target, out var cached) ? cached : new Entry(item));
        Array.Sort(entries, EntryComparer.Instance);
        cancellationToken.ThrowIfCancellationRequested();
        return new(entries);
    }

    /// <summary>Checks for a newer query at the beginning of each block.</summary>
    /// <param name="index">The current candidate.</param>
    /// <param name="superseded">The optional generation callback.</param>
    /// <returns>Whether work can be abandoned.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsObsolete(int index, Func<bool>? superseded) => (index & 0xFF) == 0 && superseded is not null && superseded();

    /// <summary>Inserts a winner into bounded sorted storage.</summary>
    /// <param name="winners">Ranked results.</param>
    /// <param name="count">Current winner count.</param>
    /// <param name="result">Candidate.</param>
    /// <returns>New winner count.</returns>
    private static int Insert(Span<Candidate> winners, int count, Candidate result)
    {
        // Entries already follow the stable tie order, so later equal scores cannot displace winners.
        if (count == winners.Length && result.Score <= winners[^1].Score)
        {
            return count;
        }

        var position = 0;
        while (position < count && winners[position].Score >= result.Score)
        {
            position++;
        }

        var length = Math.Min(count, winners.Length - 1);
        winners[position..length].CopyTo(winners[(position + 1)..]);
        winners[position] = result;
        return Math.Min(count + 1, winners.Length);
    }

    /// <summary>Stops once stable ordering proves no remaining entry can improve a full result set.</summary>
    /// <param name="winners">Ranked scratch.</param>
    /// <param name="count">Winner count.</param>
    /// <param name="entry">Current entry in ascending title-length order.</param>
    /// <param name="query">Prepared query.</param>
    /// <param name="filesOnly">File filter.</param>
    /// <returns>Whether every possible later score is already represented.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool CanStop(ReadOnlySpan<Candidate> winners, int count, in Entry entry, in PreparedQuery query, bool filesOnly)
    {
        if (count != winners.Length || entry.Result.Title.Length <= query.Text.Length)
        {
            return false;
        }

        var ceiling = (query.Text.Length == 0 ? ExactScore : PrefixScore) + (filesOnly ? 0 : ApplicationBonus);
        return winners[count - 1].Score >= ceiling;
    }

    /// <summary>Scores a candidate.</summary>
    /// <param name="entry">Candidate.</param>
    /// <param name="query">Prepared query matchers.</param>
    /// <returns>Match score.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Match(in Entry entry, in PreparedQuery query)
    {
        if ((entry.Signature & query.Signature) != query.Signature)
        {
            return 0;
        }

        if (!query.IsAscii && entry.MatchTitle is null)
        {
            return 0;
        }

        var title = entry.Result.Title;
        if (query.Text.Length == 0)
        {
            return ExactScore;
        }

        var offset = query.Find(entry);
        if (offset == 0)
        {
            return title.Length == query.Text.Length ? ExactScore : PrefixScore;
        }

        if (offset > 0)
        {
            return !char.IsLetterOrDigit(title[offset - 1]) ? WordScore : SubstringScore;
        }

        return MatchInitials(entry, query) ? InitialsScore : 0;
    }

    /// <summary>Checks cached initial prefixes before any long-prefix scan.</summary>
    /// <param name="entry">Cached title.</param>
    /// <param name="query">Prepared query.</param>
    /// <returns>Whether the initial prefix matches.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool MatchInitials(in Entry entry, in PreparedQuery query) =>
        (entry.InitialsPrefix & query.InitialMask) == query.InitialsPrefix
        && (query.Text.Length <= InlineInitials || ScanInitials(entry.Result.Title, query.Text));

    /// <summary>Matches only the required initial prefix without allocating per-entry initials strings.</summary>
    /// <param name="title">Original title.</param>
    /// <param name="query">Normalized query.</param>
    /// <returns>Whether the initial sequence starts with the query.</returns>
    private static bool ScanInitials(string title, string query)
    {
        var offset = 0;
        for (var i = 0; i < title.Length && offset < query.Length; i++)
        {
            if (!IsWordStart(title, i))
            {
                continue;
            }

            if (FoldInitial(title[i]) != query[offset])
            {
                return false;
            }

            offset++;
        }

        return offset == query.Length;
    }

    /// <summary>Identifies the original word-boundary convention.</summary>
    /// <param name="title">Original title.</param>
    /// <param name="index">Character position.</param>
    /// <returns>Whether a letter or digit starts a word.</returns>
    private static bool IsWordStart(string title, int index) => char.IsLetterOrDigit(title[index]) && (index == 0 || !char.IsLetterOrDigit(title[index - 1]));

    /// <summary>Folds a character without crossing the ordinal ASCII boundary.</summary>
    /// <param name="value">Character.</param>
    /// <returns>Ordinal comparison character.</returns>
    private static char FoldInitial(char value) => value == '\u017F' ? value : char.ToUpperInvariant(value);

    /// <summary>Builds a conservative character-set prefilter; collisions only retain extra candidates.</summary>
    /// <param name="text">Title or query.</param>
    /// <returns>Character presence buckets.</returns>
    private static ulong GetSignature(string text)
    {
        var signature = 0UL;
        foreach (var value in text)
        {
            signature |= 1UL << (FoldInitial(value) & SignatureMask);
        }

        return signature;
    }

    /// <summary>Prepares ordinal case-insensitive text while preserving the non-ASCII long-s boundary.</summary>
    /// <param name="text">Original text.</param>
    /// <returns>Text suitable for ordinal matching.</returns>
    private static string FoldCase(string text)
    {
        const char LongS = '\u017F';

        // OrdinalIgnoreCase deliberately distinguishes U+017F from ASCII S, unlike ToUpperInvariant.
        return !text.Contains(LongS) ? text.ToUpperInvariant() : string.Create(text.Length, text, static (destination, source) =>
        {
            _ = source.AsSpan().ToUpperInvariant(destination);
            for (var i = 0; i < source.Length; i++)
            {
                if (source[i] == LongS)
                {
                    destination[i] = LongS;
                }
            }
        });
    }

    /// <summary>Copies only selected records after a complete scan.</summary>
    /// <param name="winners">The ranked entry offsets.</param>
    /// <returns>The final request snapshot.</returns>
    private SearchResult[] Materialize(ReadOnlySpan<Candidate> winners)
    {
        var results = new SearchResult[winners.Length];
        for (var i = 0; i < results.Length; i++)
        {
            results[i] = _entries[winners[i].Index].Result with { Score = winners[i].Score };
        }

        return results;
    }

    /// <summary>A ranking value that avoids allocating display records for losing candidates.</summary>
    /// <param name="Index">Entry position in stable tie order.</param>
    /// <param name="Score">Query score.</param>
    private readonly record struct Candidate(int Index, int Score);

    /// <summary>Prepared matchers shared by every name in one query.</summary>
    private readonly record struct PreparedQuery
    {
        /// <summary>Initializes a new instance of the <see cref="PreparedQuery"/> struct.</summary>
        /// <param name="text">Committed input.</param>
        /// <param name="hasUnicodeTitles">Whether Unicode titles exist.</param>
        internal PreparedQuery(string text, bool hasUnicodeTitles)
        {
            Text = FoldCase(text.Trim());
            IsAscii = Ascii.IsValid(Text);
            HasSurrogates = Text.AsSpan().IndexOfAnyInRange('\uD800', '\uDFFF') >= 0;
            Signature = HasSurrogates ? 0 : GetSignature(Text);
            var prefix = 0UL;
            for (var i = 0; i < Math.Min(InlineInitials, Text.Length); i++)
            {
                prefix |= (ulong)Text[i] << (i * InitialBits);
            }

            InitialsPrefix = prefix;
            InitialMask = Text.Length >= InlineInitials ? ulong.MaxValue : (1UL << (Text.Length * InitialBits)) - 1;
            Values = SearchValues.Create([Text], IsAscii && !hasUnicodeTitles ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
            if (HasSurrogates)
            {
                Values = SearchValues.Create([Text], StringComparison.OrdinalIgnoreCase);
            }

            AsciiValues = IsAscii && hasUnicodeTitles ? SearchValues.Create([Text], StringComparison.OrdinalIgnoreCase) : Values;
        }

        /// <summary>Gets the normalized query.</summary>
        internal string Text { get; }

        /// <summary>Gets a value indicating whether the query is ASCII-only.</summary>
        internal bool IsAscii { get; }

        /// <summary>Gets the conservative character prefilter.</summary>
        internal ulong Signature { get; }

        /// <summary>Gets the packed query prefix.</summary>
        internal ulong InitialsPrefix { get; }

        /// <summary>Gets the relevant packed initial bits.</summary>
        internal ulong InitialMask { get; }

        /// <summary>Gets a value indicating whether original UTF-16 matching is required.</summary>
        private bool HasSurrogates { get; }

        /// <summary>Gets the normalized Unicode matcher.</summary>
        private SearchValues<string> Values { get; }

        /// <summary>Gets the original ASCII title matcher.</summary>
        private SearchValues<string> AsciiValues { get; }

        /// <summary>Finds the first title match.</summary>
        /// <param name="entry">Cached entry.</param>
        /// <returns>UTF-16 match position or minus one.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal int Find(in Entry entry)
        {
            var title = HasSurrogates ? entry.Result.Title : entry.MatchTitle ?? entry.Result.Title;
            return title.AsSpan().IndexOfAny(entry.MatchTitle is null ? AsciiValues : Values);
        }
    }

    /// <summary>A cached search name.</summary>
    [System.Diagnostics.DebuggerDisplay("{Result.Title}")]
    private readonly record struct Entry
    {
        /// <summary>Initializes a new instance of the <see cref="Entry"/> class.</summary>
        /// <param name="result">Target.</param>
        internal Entry(SearchResult result)
        {
            Result = result;
            MatchTitle = Ascii.IsValid(result.Title) ? null : FoldCase(result.Title);
            Signature = GetSignature(MatchTitle ?? result.Title);
            InitialsPrefix = GetInitialsPrefix(result.Title);
        }

        /// <summary>Gets the target.</summary>
        internal SearchResult Result { get; }

        /// <summary>Gets the normalized Unicode title, or null for ASCII-only titles.</summary>
        internal string? MatchTitle { get; }

        /// <summary>Gets the conservative title character prefilter.</summary>
        internal ulong Signature { get; }

        /// <summary>Gets the packed initial prefix.</summary>
        internal ulong InitialsPrefix { get; }

        /// <summary>Packs the first few initials without allocating a string.</summary>
        /// <param name="title">Original title.</param>
        /// <returns>Packed ordinal initials.</returns>
        private static ulong GetInitialsPrefix(string title)
        {
            var prefix = 0UL;
            var count = 0;
            for (var i = 0; i < title.Length && count < InlineInitials; i++)
            {
                if (!IsWordStart(title, i))
                {
                    continue;
                }

                prefix |= (ulong)FoldInitial(title[i]) << (count * InitialBits);
                count++;
            }

            return prefix;
        }
    }

    /// <summary>Stable, query-independent tie ordering.</summary>
    private sealed class EntryComparer : IComparer<Entry>
    {
        /// <summary>Shared comparer.</summary>
        internal static readonly EntryComparer Instance = new();

        /// <inheritdoc/>
        public int Compare(Entry x, Entry y)
        {
            var length = x.Result.Title.Length.CompareTo(y.Result.Title.Length);
            return length != 0 ? length : StringComparer.OrdinalIgnoreCase.Compare(x.Result.Target, y.Result.Target);
        }
    }
}
