// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Search.Tests;

/// <summary>Checks packed page searches against ordinal filename matching across page boundaries.</summary>
public sealed class DriveGroupTests
{
    /// <summary>Root of the synthetic names.</summary>
    private const string Root = @"C:\Drive";

    /// <summary>Compares ordered search and visitor results on threshold, full and partial pages.</summary>
    /// <param name="count">Number of packed paths.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(255)]
    [Arguments(256)]
    [Arguments(257)]
    [Arguments(511)]
    [Arguments(512)]
    [Arguments(513)]
    [Arguments(2047)]
    [Arguments(2048)]
    [Arguments(2049)]
    [Arguments(4095)]
    [Arguments(4096)]
    public async Task SearchAndVisitMatchOrdinalComparison(int count)
    {
        var paths = CreatePaths(count);
        var created = DrivePage.Create(paths);
        var loaded = DrivePage.Load(created.Data, Root);
        string[] queries = [string.Empty, "a", "AB", "ABC", "xyz", "ABCXYZ", "!BC", "é", "CAFÉ", "Σ", "𐐀", "service", "end-marker", "nothing matches", "12", "255", "2047", "1.TxT"];
        foreach (var query in queries)
        {
            var expected = Array.FindAll(paths, path => Path.GetFileName(path.AsSpan()).Contains(query, StringComparison.OrdinalIgnoreCase));
            await ComparePage(created, query, expected);
            await ComparePage(loaded, query, expected);
        }
    }

    /// <summary>Checks short and Unicode queries against an independent ordered scan across sparse groups.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SparseShortAndUnicodeQueriesMatchOrdinalComparison()
    {
        const int Count = 1024;
        const int Second = 127;
        const int Third = 350;
        const int Fourth = 514;
        const int Fifth = 777;
        var paths = new string[Count];
        for (var index = 0; index < paths.Length; index++)
        {
            var name = index switch
            {
                1 => "qz-rare",
                Second => "Café-Σ",
                Third => "ſervice-İstanbul",
                Fourth => "dotless-ı",
                Fifth => "supplement-𐐨",
                _ => "ordinary",
            };
            paths[index] = $@"{Root}\folder\{name}-{index:D4}.txt";
        }

        var created = DrivePage.Create(paths);
        var loaded = DrivePage.Load(created.Data, Root);
        string[] queries =
        [
            "q", "QZ", "zz", "1", "99", "é", "É", "σ", "Σ", "ſ", "S",
            "İ", "i", "ı", "𐐀", "𐐨", "\uD801", "\uDC00", "\uDC28", "Qé",
        ];

        foreach (var query in queries)
        {
            var expected = Array.FindAll(paths, path => Path.GetFileName(path.AsSpan()).Contains(query, StringComparison.OrdinalIgnoreCase));
            await ComparePage(created, query, expected);
            await ComparePage(loaded, query, expected);
        }
    }

    /// <summary>Verifies the runtime comparison boundary used to skip ASCII-only groups.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task NonAsciiUnitsNeverMatchAsciiNames()
    {
        const int AsciiCount = 128;
        var ascii = string.Create(AsciiCount, 0, static (chars, _) =>
        {
            for (var i = 0; i < chars.Length; i++)
            {
                chars[i] = (char)i;
            }
        });
        Span<char> unit = stackalloc char[1];
        var value = AsciiCount;
        for (; value <= char.MaxValue; value++)
        {
            unit[0] = (char)value;
            if (ascii.AsSpan().Contains(unit, StringComparison.OrdinalIgnoreCase))
            {
                break;
            }
        }

        await Assert.That(value).IsGreaterThan((int)char.MaxValue);
    }

    /// <summary>Disjoint groups cannot satisfy the query even when every fragment occurs.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DisjointGroupsDoNotAllocate()
    {
        const int Count = 2048;
        const int Split = Count >> 1;
        const int Passes = 128;
        const string Query = "abcdef";
        var paths = new string[Count];
        for (var i = 0; i < Count; i++)
        {
            paths[i] = $@"{Root}\{(i < Split ? "abcd" : "cdef")}-{i}.bin";
        }

        var page = DrivePage.Create(paths);
        var matches = new List<string>();
        Func<ReadOnlySpan<char>, ReadOnlySpan<char>, bool> reject = static (_, _) => throw new InvalidOperationException();
        page.Search(Query, matches, Count);
        page.Visit(Query, reject);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var pass = 0; pass < Passes; pass++)
        {
            page.Search(Query, matches, Count);
            page.Visit(Query, reject);
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        await Assert.That(allocated).IsZero();
        await Assert.That(matches.Count).IsZero();
    }

    /// <summary>Checks existing results, result caps, seen paths and early visitor exit.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SearchLimitsAndVisitorStopsPreserveOrder()
    {
        const int Entries = 2049;
        const string Existing = "existing";
        const int Limit = 17;
        var paths = CreatePaths(Entries);
        var page = DrivePage.Create(paths);
        var expected = Array.FindAll(paths, static path => Path.GetFileName(path.AsSpan()).Contains("abc", StringComparison.OrdinalIgnoreCase));
        var limited = new List<string> { Existing };
        page.Search("ABC", limited, Limit);
        await Assert.That(limited[0]).IsEqualTo(Existing);
        await Assert.That(limited.GetRange(1, limited.Count - 1).SequenceEqual(expected[..(Limit - 1)])).IsTrue();

        var full = new List<string> { Existing };
        page.Search("abc", full, 1);
        await Assert.That(full.SequenceEqual([Existing])).IsTrue();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { expected[0] };
        var unseen = new List<string>();
        page.Search("abc", unseen, Entries, seen, null);
        await Assert.That(unseen.SequenceEqual(expected[1..])).IsTrue();

        var visited = new List<string>();
        page.Visit("abc", (directory, name) =>
        {
            visited.Add(string.Concat(directory, name));
            return visited.Count < Limit;
        });
        await Assert.That(visited.SequenceEqual(expected[..Limit])).IsTrue();
    }

    /// <summary>Checks one page against a separately computed expected sequence.</summary>
    /// <param name="page">Created or loaded packed page.</param>
    /// <param name="query">Filename substring.</param>
    /// <param name="expected">Matches in insertion order.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    private static async Task ComparePage(DrivePage page, string query, string[] expected)
    {
        var matches = new List<string>();
        page.Search(query, matches, int.MaxValue);
        await Assert.That(matches.SequenceEqual(expected)).IsTrue();
        var visited = new List<string>();
        page.Visit(query, (directory, name) =>
        {
            visited.Add(string.Concat(directory, name));
            return true;
        });
        await Assert.That(visited.SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Creates names with separated fragments, case variants, collisions and Unicode.</summary>
    /// <param name="count">Number of paths.</param>
    /// <returns>Canonical synthetic paths.</returns>
    private static string[] CreatePaths(int count)
    {
        const int Variants = 4;
        const int Folders = 5;
        const int Accented = 2;
        var paths = new string[count];
        for (var index = 0; index < paths.Length; index++)
        {
            var name = (index % Variants) switch
            {
                0 => "abc-alpha",
                1 => "xyz-omega",
                Accented => "Café-Σ",
                _ => "ſervice-𐐨",
            };
            paths[index] = $@"{Root}\folder{index % Folders}\{name}-{index}.txt";
        }

        if (paths.Length > 0)
        {
            paths[^1] = $@"{Root}\tail\end-marker-abc.txt";
        }

        return paths;
    }
}
