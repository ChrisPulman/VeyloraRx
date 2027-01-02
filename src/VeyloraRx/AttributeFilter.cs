// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx;

/// <summary>Edits one attribute condition without disturbing the other search terms.</summary>
internal static class AttributeFilter
{
    /// <summary>Checks whether an attribute condition is present in a search expression.</summary>
    /// <param name="query">Expression without the connected-drive prefix.</param>
    /// <param name="term">Attribute condition, or empty to check for an empty expression.</param>
    /// <param name="offset">Position after the optional drive prefix.</param>
    /// <returns>Whether the condition is present.</returns>
    internal static bool Contains(string query, string term, int offset = 0) =>
        term.Length == 0 ? query.Length == offset : Find(query, term, offset, out _, out _);

    /// <summary>Adds an absent condition or removes all equivalent conditions.</summary>
    /// <param name="query">Expression without the connected-drive prefix.</param>
    /// <param name="term">Nonempty attribute condition.</param>
    /// <returns>The edited expression.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The input exceeds the native edit limit.</exception>
    internal static string Toggle(string query, string term)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(query.Length, Desktop.InputLength);
        if (!Find(query, term, 0, out var begin, out var end))
        {
            if ((query.AsSpan().Count('"') & 1) != 0)
            {
                return $"{term} {query}";
            }

            return query.Length == 0 || char.IsWhiteSpace(query[^1]) ? string.Concat(query, term) : $"{query} {term}";
        }

        Span<char> output = stackalloc char[Desktop.InputLength];
        var written = 0;
        var source = 0;
        do
        {
            var prefix = query.AsSpan(source, begin - source).TrimEnd();
            if (written == 0)
            {
                prefix = prefix.TrimStart();
            }

            prefix.CopyTo(output[written..]);
            written += prefix.Length;
            source = end;
        }
        while (Find(query, term, source, out begin, out end));

        var suffix = query.AsSpan(source);
        if (written == 0)
        {
            suffix = suffix.TrimStart();
        }

        return string.Concat(output[..written], suffix);
    }

    /// <summary>Finds the next matching term using the search parser's quote rules.</summary>
    /// <param name="query">Expression.</param>
    /// <param name="term">Condition to locate.</param>
    /// <param name="start">First character to inspect.</param>
    /// <param name="begin">Start of the matching token.</param>
    /// <param name="end">Exclusive end of the matching token.</param>
    /// <returns>Whether a match was found.</returns>
    private static bool Find(string query, string term, int start, out int begin, out int end)
    {
        begin = start;
        while (begin < query.Length)
        {
            if (char.IsWhiteSpace(query[begin]))
            {
                begin++;
                continue;
            }

            end = FileQuery.TokenEnd(query, begin);
            if (Matches(query.AsSpan(begin, end - begin), term))
            {
                return true;
            }

            begin = end;
        }

        end = begin;
        return false;
    }

    /// <summary>Compares an operator and its quote-trimmed value.</summary>
    /// <param name="token">Complete query token.</param>
    /// <param name="term">Expected operator and value.</param>
    /// <returns>Whether the parser would see the same condition.</returns>
    private static bool Matches(ReadOnlySpan<char> token, string term)
    {
        var separator = token.IndexOf(':');
        var expected = term.IndexOf(':');
        return separator >= 0 && expected >= 0
            && token[..separator].Equals(term.AsSpan(0, expected), StringComparison.OrdinalIgnoreCase)
            && token[(separator + 1)..].Trim('"').Equals(term.AsSpan(expected + 1), StringComparison.OrdinalIgnoreCase);
    }
}
