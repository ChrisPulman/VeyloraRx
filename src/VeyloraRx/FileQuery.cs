// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Globalization;
using System.IO.Enumeration;
using System.Runtime.InteropServices;
using VeyloraRx.Shelf;

namespace VeyloraRx;

/// <summary>Combines explicit filename, metadata and literal text conditions.</summary>
internal sealed class FileQuery
{
    /// <summary>Whole filename wildcard operator.</summary>
    private const string Glob = "glob";

    /// <summary>Literal content operator.</summary>
    private const string Content = "content";

    /// <summary>Modification time operator.</summary>
    private const string Modified = "modified";

    /// <summary>Attribute operator.</summary>
    private const string AttributeKey = "attr";

    /// <summary>Sentinel for an unknown attribute name.</summary>
    private const FileAttributes Invalid = (FileAttributes)(-1);

    /// <summary>Whether to include the parent directory during folder matching.</summary>
    private readonly bool _hasPathFilter;

    /// <summary>Parsed conditions, evaluated in inexpensive-first order.</summary>
    private readonly (string Kind, string Value)[] _conditions;

    /// <summary>Comparison operands parsed once for the entire search.</summary>
    private readonly List<(string Kind, string Operator, long Expected)> _comparisons = [];

    /// <summary>Required Windows flags, combined once per query.</summary>
    private FileAttributes _required;

    /// <summary>All required literals in a single streaming search.</summary>
    private List<string>? _literals;

    /// <summary>Initializes a new instance of the <see cref="FileQuery"/> class.</summary>
    /// <param name="conditions">Parsed conditions.</param>
    private FileQuery((string Kind, string Value)[] conditions)
    {
        _conditions = conditions;
        Name = string.Empty;
        foreach (var condition in conditions)
        {
            if (condition.Kind == "path")
            {
                _hasPathFilter = true;
                continue;
            }

            if (condition.Kind is not ("name" or "ext" or Glob))
            {
                CompileCondition(condition);
                continue;
            }

            var literal = condition.Kind == Glob ? LongestLiteral(condition.Value) : condition.Value;
            if (condition.Kind == "ext")
            {
                literal = literal.TrimStart('.');
                if (literal.Length != 0)
                {
                    literal = $".{literal}";
                }
            }

            if (literal.Length > Name.Length)
            {
                Name = literal;
            }
        }
    }

    /// <summary>Gets the most selective literal filename prefilter.</summary>
    internal string Name { get; }

    /// <summary>Gets a value indicating whether matching requires content reads.</summary>
    internal bool ReadsContent => _literals is not null;

    /// <summary>Parses explicit operators while retaining ordinary filename terms.</summary>
    /// <param name="query">Search expression.</param>
    /// <returns>Conditions or null for an ordinary filename search.</returns>
    internal static FileQuery? Parse(string query)
    {
        if (query.AsSpan().IndexOfAny(':', '*', '?') < 0)
        {
            return null;
        }

        var conditions = new List<(string Kind, string Value)>();
        var explicitQuery = false;
        var start = 0;
        while (start < query.Length)
        {
            if (char.IsWhiteSpace(query[start]))
            {
                start++;
                continue;
            }

            var end = TokenEnd(query, start);
            var word = query[start..end];
            var separator = word.IndexOf(':');
            var kind = separator < 0 ? string.Empty : word[..separator].ToLowerInvariant();
            if (Recognized(kind))
            {
                explicitQuery = true;
                conditions.Add((kind, word[(separator + 1)..].Trim('"')));
            }
            else
            {
                var wildcard = word.AsSpan().ContainsAny('*', '?');
                explicitQuery |= wildcard;
                conditions.Add((wildcard ? Glob : "name", word.Trim('"')));
            }

            start = end;
        }

        return explicitQuery ? new([.. conditions]) : null;
    }

    /// <summary>Finds the end of one quoted search term.</summary>
    /// <param name="query">Expression.</param>
    /// <param name="start">Term offset.</param>
    /// <returns>The exclusive end.</returns>
    internal static int TokenEnd(string query, int start)
    {
        var end = start;
        var quoted = false;
        while (end < query.Length && (quoted || !char.IsWhiteSpace(query[end])))
        {
            if (query[end] == '"')
            {
                quoted = !quoted;
            }

            end++;
        }

        return end;
    }

    /// <summary>Applies cheap path predicates before metadata and content reads.</summary>
    /// <param name="path">Candidate file.</param>
    /// <param name="token">Cancellation of the active search.</param>
    /// <returns>Whether every condition matches.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal bool Matches(string path, CancellationToken token) => Matches(path, static () => false, token);

    /// <summary>Applies conditions while observing a superseded launcher request.</summary>
    /// <param name="path">Candidate file.</param>
    /// <param name="obsolete">Whether a newer request has superseded this search.</param>
    /// <param name="token">Cancellation of the active search.</param>
    /// <returns>Whether every condition matches.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal bool Matches(string path, Func<bool> obsolete, CancellationToken token) => Matches(path, null, obsolete, token);

    /// <summary>Uses the current folder snapshot when one is available.</summary>
    /// <param name="path">Candidate path.</param>
    /// <param name="entry">Metadata already obtained during folder enumeration.</param>
    /// <param name="obsolete">Reports a superseding query.</param>
    /// <param name="token">Query lifetime.</param>
    /// <returns>Whether every condition is satisfied.</returns>
    internal bool Matches(string path, FolderItem? entry, Func<bool> obsolete, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return MatchesPath(path) && MatchesData(path, entry, obsolete, token);
    }

    /// <summary>Skips the entire folder if any requested flag is absent.</summary>
    /// <param name="snapshot">Enumerated folder and aggregate attributes.</param>
    /// <param name="token">Query lifetime.</param>
    /// <returns>Rows matching all conditions.</returns>
    internal FolderMatches Filter(FolderSnapshot snapshot, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return (snapshot.Attributes & _required) == _required
            ? snapshot.Match(Name, item => MatchesFolder(snapshot.Directory, item, token), token)
            : default;
    }

    /// <summary>Reuses the enumerated name for predicates that need no full path.</summary>
    /// <param name="directory">Snapshot directory.</param>
    /// <param name="item">Enumerated file metadata.</param>
    /// <param name="token">Query lifetime.</param>
    /// <returns>Whether the row matches.</returns>
    internal bool MatchesFolder(string directory, in FolderItem item, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!MetadataMatches(item.Name, item) || !(_hasPathFilter ? MatchesJoinedPath(directory, item.Name) : MatchesPath(item.Name)))
        {
            return false;
        }

        return !ReadsContent || TextFileSearch.ContainsAll(Path.Join(directory, item.Name), CollectionsMarshal.AsSpan(_literals), static () => false, token);
    }

    /// <summary>Tests packed path text before allocating a file system path.</summary>
    /// <param name="path">The complete candidate path.</param>
    /// <returns>Whether all literal path conditions match.</returns>
    internal bool MatchesPath(ReadOnlySpan<char> path)
    {
        if (_required == Invalid)
        {
            return false;
        }

        foreach (var condition in _conditions)
        {
            if (!Cheap(path, condition.Kind, condition.Value))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Checks metadata and text after the candidate passed its path predicates.</summary>
    /// <param name="path">Candidate file.</param>
    /// <param name="entry">Optional snapshot metadata.</param>
    /// <param name="obsolete">Whether a newer search is pending.</param>
    /// <param name="token">Search lifetime.</param>
    /// <returns>Whether all remaining predicates match.</returns>
    internal bool MatchesData(string path, FolderItem? entry, Func<bool> obsolete, CancellationToken token) =>
        MetadataMatches(path, entry) && (!ReadsContent || TextFileSearch.ContainsAll(path, CollectionsMarshal.AsSpan(_literals), obsolete, token));

    /// <summary>Recognizes supported operators.</summary>
    /// <param name="kind">Operator name.</param>
    /// <returns>Whether the operator is supported.</returns>
    private static bool Recognized(string kind) => kind is Glob or "name" or "path" or "ext" or "size" or Modified or Content or AttributeKey;

    /// <summary>Chooses a mandatory substring for the packed index and folder prefilters.</summary>
    /// <param name="pattern">Whole filename pattern.</param>
    /// <returns>The first longest run between wildcards.</returns>
    private static string LongestLiteral(string pattern)
    {
        ReadOnlySpan<char> longest = default;
        var text = pattern.AsSpan();
        foreach (var range in text.SplitAny("*?"))
        {
            var literal = text[range];
            if (literal.Length > longest.Length)
            {
                longest = literal;
            }
        }

        return longest.ToString();
    }

    /// <summary>Matches a condition without opening the candidate.</summary>
    /// <param name="path">Candidate path.</param>
    /// <param name="kind">Operator.</param>
    /// <param name="value">Literal value.</param>
    /// <returns>Whether the path is eligible.</returns>
    private static bool Cheap(ReadOnlySpan<char> path, string kind, string value) => kind switch
    {
        Glob => !value.Contains('\\') && FileSystemName.MatchesSimpleExpression(value, Path.GetFileName(path)),
        "name" => Path.GetFileName(path).Contains(value.AsSpan(), StringComparison.OrdinalIgnoreCase),
        "path" => path.Contains(value, StringComparison.OrdinalIgnoreCase),
        "ext" => Path.GetExtension(path).TrimStart('.').Equals(value.AsSpan().TrimStart('.'), StringComparison.OrdinalIgnoreCase),
        _ => true,
    };

    /// <summary>Compares two numeric metadata values.</summary>
    /// <param name="actual">Actual metadata.</param>
    /// <param name="expected">Requested metadata.</param>
    /// <param name="comparison">Operator.</param>
    /// <returns>Whether the comparison holds.</returns>
    private static bool Compare(long actual, long expected, ReadOnlySpan<char> comparison) => comparison switch
        {
            ">" => actual > expected,
            ">=" => actual >= expected,
            "<" => actual < expected,
            "<=" => actual <= expected,
            "" or "=" => actual == expected,
            _ => false,
        };

    /// <summary>Decodes a metadata operand.</summary>
    /// <param name="kind">Metadata kind.</param>
    /// <param name="operand">Requested value.</param>
    /// <param name="expected">Decoded value.</param>
    /// <returns>Whether decoding succeeds.</returns>
    private static bool Expected(string kind, ReadOnlySpan<char> operand, out long expected)
    {
        if (kind != Modified)
        {
            return Size(operand, out expected);
        }

        var valid = DateTime.TryParse(operand, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var date);
        expected = date.Ticks;
        return valid;
    }

    /// <summary>Reads a byte count with optional binary KB or MB units.</summary>
    /// <param name="value">User supplied count.</param>
    /// <param name="size">Byte count.</param>
    /// <returns>Whether the input is valid.</returns>
    private static bool Size(ReadOnlySpan<char> value, out long size)
    {
        const long Kilobyte = 1024;
        const long Megabyte = Kilobyte * Kilobyte;
        const int SuffixLength = 2;
        var multiplier = 1L;
        if (value.EndsWith("KB", StringComparison.OrdinalIgnoreCase))
        {
            multiplier = Kilobyte;
            value = value[..^SuffixLength];
        }
        else if (value.EndsWith("MB", StringComparison.OrdinalIgnoreCase))
        {
            multiplier = Megabyte;
            value = value[..^SuffixLength];
        }

        size = 0;
        if (!long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) || parsed > long.MaxValue / multiplier)
        {
            return false;
        }

        size = parsed * multiplier;
        return true;
    }

    /// <summary>Reads live metadata once for an indexed candidate that may have moved.</summary>
    /// <param name="path">Candidate filename.</param>
    /// <returns>The current file information, or null for inaccessible files.</returns>
    private static FolderItem? Inspect(string path)
    {
        try
        {
            var information = new FileInfo(path);
            return information.Exists
                ? new FolderItem(string.Empty, false, information.Length, information.LastWriteTimeUtc.Ticks) { Attributes = information.Attributes }
                : null;
        }
        catch (Exception error) when (DriveCatalog.Recoverable(error))
        {
            return null;
        }
    }

    /// <summary>Prepares a metadata or content predicate once.</summary>
    /// <param name="condition">Parsed operator and operand.</param>
    private void CompileCondition((string Kind, string Value) condition)
    {
        if (condition.Kind == AttributeKey)
        {
            _required |= condition.Value.ToLowerInvariant() switch
            {
                "offline" => FileAttributes.Offline,
                "pinned" => SyncState.Pinned,
                "unpinned" => SyncState.Unpinned,
                "readonly" => FileAttributes.ReadOnly,
                "hidden" => FileAttributes.Hidden,
                "archive" => FileAttributes.Archive,
                "compressed" => FileAttributes.Compressed,
                "encrypted" => FileAttributes.Encrypted,
                "reparse" => FileAttributes.ReparsePoint,
                "system" => FileAttributes.System,
                _ => Invalid,
            };
            return;
        }

        if (condition.Kind == Content)
        {
            (_literals ??= []).Add(condition.Value);
            return;
        }

        Compile(condition.Kind, condition.Value);
    }

    /// <summary>Separates the comparison and operand before scanning candidates.</summary>
    /// <param name="kind">Size or last modification time.</param>
    /// <param name="expression">Comparison and value.</param>
    private void Compile(string kind, string expression)
    {
        var length = 0;
        while (length < expression.Length && expression[length] is '<' or '>' or '=')
        {
            length++;
        }

        var valid = Expected(kind, expression.AsSpan(length), out var expected);
        _comparisons.Add((kind, valid ? expression[..length] : "invalid", expected));
    }

    /// <summary>Tests the exact joined path without allocating a string per row.</summary>
    /// <param name="directory">Snapshot directory.</param>
    /// <param name="name">File or folder name.</param>
    /// <returns>Whether all path conditions match.</returns>
    private bool MatchesJoinedPath(string directory, string name)
    {
        const int StackLimit = 512;
        var length = checked(directory.Length + name.Length + 1);
        char[]? rental = null;
        Span<char> path = length <= StackLimit ? stackalloc char[length] : (rental = ArrayPool<char>.Shared.Rent(length));
        try
        {
            // Capacity includes both inputs and the optional separator.
            _ = Path.TryJoin(directory, name, path, out var written);
            return MatchesPath(path[..written]);
        }
        finally
        {
            if (rental is not null)
            {
                ArrayPool<char>.Shared.Return(rental, true);
            }
        }
    }

    /// <summary>Uses available snapshot metadata or one live lookup for all predicates.</summary>
    /// <param name="path">Candidate.</param>
    /// <param name="entry">Optional folder metadata.</param>
    /// <returns>Whether metadata matches.</returns>
    private bool MetadataMatches(string path, FolderItem? entry)
    {
        if (_required == 0 && _comparisons.Count == 0 && !(ReadsContent && entry.HasValue))
        {
            return true;
        }

        if ((entry ?? Inspect(path)) is not { } item || item.IsDirectory || (item.Attributes & _required) != _required)
        {
            return false;
        }

        return MatchesValues(item);
    }

    /// <summary>Checks file values after matching the required flags.</summary>
    /// <param name="item">Existing metadata.</param>
    /// <returns>Whether file comparisons pass.</returns>
    private bool MatchesValues(in FolderItem item)
    {
        if ((_comparisons.Count != 0 || ReadsContent) && (item.Attributes & (SyncState.Remote | FileAttributes.ReparsePoint)) != 0)
        {
            return false;
        }

        foreach (var comparison in _comparisons)
        {
            var actual = comparison.Kind == "size" ? item.Size : item.ModifiedTicks;
            if (!Compare(actual, comparison.Expected, comparison.Operator))
            {
                return false;
            }
        }

        return true;
    }
}
