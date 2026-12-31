// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Runtime.InteropServices;

namespace VeyloraRx.Search.Tests;

/// <summary>Verifies compact page matching and validation of untrusted cached data.</summary>
public sealed class DrivePageTests
{
    /// <summary>Canonical root.</summary>
    private const string Root = @"C:\Drive";

    /// <summary>Directory prefix.</summary>
    private const string Prefix = $@"{Root}\";

    /// <summary>Representative file.</summary>
    private const string FilePath = $"{Prefix}file.txt";

    /// <summary>Search result capacity.</summary>
    private const int ResultLimit = 10;

    /// <summary>Header and single entry bytes.</summary>
    private const int RecordBytes = 28;

    /// <summary>Checks allocation-free reuse, ordered matching and changed directory and file names.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task WarmRefreshUsesExactPaths()
    {
        const int Passes = 256;
        const string Other = $"{Prefix}next.txt";
        var paths = new List<string> { FilePath, Other };
        var page = DrivePage.Load(DrivePage.Create(paths).Data, Root);
        _ = page.Refresh(paths);
        var reused = true;
        var start = GC.GetAllocatedBytesForCurrentThread();
        for (var pass = 0; pass < Passes; pass++)
        {
            reused &= ReferenceEquals(page, page.Refresh(paths));
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - start;
        await Assert.That(reused).IsTrue();
        await Assert.That(allocated).IsEqualTo(0L);
        await Assert.That(page.Refresh([FilePath]).Count).IsEqualTo(1);
        await Assert.That(ReferenceEquals(page, page.Refresh([Other, FilePath]))).IsFalse();
        await Assert.That(ReferenceEquals(page, page.Refresh([FilePath, $"{Prefix}NEXT.txt"]))).IsFalse();
        await Assert.That(ReferenceEquals(page, page.Refresh([FilePath, Other.ToUpperInvariant()]))).IsFalse();
        await Assert.That(ReferenceEquals(page, page.Refresh([FilePath, $"{Other}x"]))).IsFalse();
        await Assert.That(() => page.Refresh(null!)).Throws<ArgumentNullException>();
        await Assert.That(() => page.Refresh([FilePath, "relative"])).Throws<ArgumentException>();
    }

    /// <summary>Validates filtering against exact substring matches across different directory prefixes.</summary>
    /// <returns>Assertion task.</returns>
    [Test]
    public async Task LargePageMatches()
    {
        const int Entries = 512;
        var paths = new string[Entries];
        for (var i = 0; i < paths.Length; i++)
        {
            paths[i] = Path.Combine(Root, (i & 1) == 0 ? "Alpha" : "Beta", $"révision archive-{i}.txt");
        }

        var page = DrivePage.Load(DrivePage.Create(paths).Data, Root);
        await Assert.That(ReferenceEquals(page, page.Refresh(paths))).IsTrue();
        foreach (var term in new[] { "xxz", "révision", "e-", "ChIvE-31.", "RÉV", "xT", "IVE-511", "rch!vE", "archive-no" })
        {
            var matches = new List<string>();
            var expected = new List<string>();
            page.Search(term, matches, Entries);
            foreach (var path in paths)
            {
                if (Path.GetFileName(path).Contains(term, StringComparison.OrdinalIgnoreCase))
                {
                    expected.Add(path);
                }
            }

            await Assert.That(matches.SequenceEqual(expected)).IsTrue();
        }
    }

    /// <summary>Checks literal Unicode matching against the framework's ordinal comparison.</summary>
    /// <param name="name">Filename text.</param>
    /// <param name="query">Literal query.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("Résumé [v2].txt", "RÉSUMÉ [")]
    [Arguments("資料 計画.txt", "資料 計")]
    [Arguments("σς.txt", "ΣΣ")]
    [Arguments("𐐨.txt", "𐐀")]
    [Arguments("ſervice.txt", "service")]
    [Arguments("İ.txt", "i")]
    [Arguments("Alpha.txt", "missing")]
    [Arguments("Alpha.txt", "")]
    public async Task Search_PreservesOrdinalMatching(string name, string query)
    {
        var path = Prefix + name;
        var page = DrivePage.Create([path]);
        var matches = new List<string>();
        page.Search(query, matches, ResultLimit);
        await Assert.That(matches.Count).IsEqualTo(name.Contains(query, StringComparison.OrdinalIgnoreCase) ? 1 : 0);
        foreach (var match in matches)
        {
            await Assert.That(match).IsEqualTo(path);
        }
    }

    /// <summary>Checks buffer reuse, folder prefix sharing and append limits.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Create_SharesDirectoriesAndPreservesOrder()
    {
        string[] paths = [@"C:\Drive\long folder name repeated directory segment\first.txt", @"C:\Drive\long folder name repeated directory segment\second.txt", @"C:\Drive\other\third.txt"];
        var page = DrivePage.Create(paths);
        var loaded = DrivePage.Load(page.Data, @"c:\drive");
        await Assert.That(ReferenceEquals(page.Data, loaded.Data)).IsTrue();
        await Assert.That(page.Count).IsEqualTo(paths.Length);
        var fullPathBytes = 0;
        foreach (var path in paths)
        {
            fullPathBytes += path.Length * sizeof(char);
        }

        await Assert.That(page.Data.Length < fullPathBytes).IsTrue();
        var matches = new List<string> { "earlier" };
        loaded.Search(".TXT", matches, paths.Length);
        await Assert.That(matches.Count).IsEqualTo(paths.Length);
        await Assert.That(matches[0]).IsEqualTo("earlier");
        await Assert.That(matches[1]).IsEqualTo(paths[0]);
        await Assert.That(matches[2]).IsEqualTo(paths[1]);
        matches.Clear();
        loaded.Search(string.Empty, matches, ResultLimit);
        for (var i = 0; i < paths.Length; i++)
        {
            await Assert.That(matches[i]).IsEqualTo(paths[i]);
        }

        loaded.Search(string.Empty, matches, 0);
        await Assert.That(matches.Count).IsEqualTo(paths.Length);
        matches.Clear();
        loaded.Search("long folder", matches, ResultLimit);
        await Assert.That(matches.Count).IsEqualTo(0);
        await Assert.That(DrivePage.Load(page.Data, @"C:\").Count).IsEqualTo(paths.Length);
    }

    /// <summary>Checks empty pages and search argument validation.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EmptyPage_AndNullArguments()
    {
        var page = DrivePage.Load(DrivePage.Create([]).Data, Prefix);
        var matches = new List<string>();
        page.Search(string.Empty, matches, ResultLimit);
        await Assert.That(page.Count).IsEqualTo(0);
        await Assert.That(matches.Count).IsEqualTo(0);
        await Assert.That(static () => DrivePage.Create(null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => DrivePage.Load(null!, @"C:\")).Throws<ArgumentNullException>();
        await Assert.That(() => DrivePage.Load(page.Data, null!)).Throws<ArgumentNullException>();
        await Assert.That(() => DrivePage.Load(page.Data, "relative")).Throws<ArgumentException>();
        await Assert.That(() => page.Search(null!, matches, ResultLimit)).Throws<ArgumentNullException>();
        await Assert.That(() => page.Search(string.Empty, null!, ResultLimit)).Throws<ArgumentNullException>();
    }

    /// <summary>Checks file path and page size limits at construction.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Create_RejectsInvalidOrOversizedInput()
    {
        const int ExcessivePathLength = 32_768;
        const int ExcessiveCount = 4_097;
        const int PageSize = 4_096;
        const int LongNameLength = 2_100;
        await Assert.That(static () => DrivePage.Create(["relative.txt"])).Throws<ArgumentException>();
        await Assert.That(static () => DrivePage.Create([@"C:\" + new string('a', ExcessivePathLength)])).Throws<ArgumentException>();
        await Assert.That(static () => DrivePage.Create([Prefix])).Throws<InvalidDataException>();
        await Assert.That(static () => DrivePage.Create([@"C:\Drive\a:b.txt"])).Throws<InvalidDataException>();
        await Assert.That(static () => DrivePage.Create(new string[ExcessiveCount])).Throws<ArgumentOutOfRangeException>();
        var oversized = new string[PageSize];
        for (var i = 0; i < oversized.Length; i++)
        {
            oversized[i] = Prefix + i + new string('x', LongNameLength);
        }

        await Assert.That(() => DrivePage.Create(oversized)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Checks invalid header fields.</summary>
    /// <param name="field">Header integer index.</param>
    /// <param name="value">Corrupt field value.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, 0)]
    [Arguments(1, 2)]
    [Arguments(2, -1)]
    [Arguments(2, 4_097)]
    public async Task Load_RejectsHeader(int field, int value)
    {
        var data = DrivePage.Create([]).Data;
        MemoryMarshal.Cast<byte, int>(data)[field] = value;
        await Assert.That(() => DrivePage.Load(data, Root)).Throws<InvalidDataException>();
    }

    /// <summary>Checks short, oversized and oddly sized buffers.</summary>
    /// <param name="length">Buffer byte count.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(11)]
    [Arguments(13)]
    [Arguments((16 * 1024 * 1024) + 2)]
    public async Task Load_RejectsInvalidLength(int length) =>
        await Assert.That(() => DrivePage.Load(new byte[length], Root)).Throws<InvalidDataException>();

    /// <summary>Checks records whose declared count exceeds the buffer.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Load_RejectsTruncatedRecords()
    {
        var data = DrivePage.Create([]).Data;
        MemoryMarshal.Cast<byte, int>(data)[2] = 1;
        await Assert.That(() => DrivePage.Load(data, Root)).Throws<InvalidDataException>();
    }

    /// <summary>Checks negative, unaligned, empty, overlong and overflowing slices.</summary>
    /// <param name="field">Packed integer index.</param>
    /// <param name="value">Corrupt field value.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(3, 0)]
    [Arguments(3, 29)]
    [Arguments(4, 0)]
    [Arguments(4, -1)]
    [Arguments(4, 32_768)]
    [Arguments(3, 2_147_483_646)]
    [Arguments(5, 0)]
    [Arguments(6, 0)]
    public async Task Load_RejectsInvalidStringRange(int field, int value)
    {
        var data = DrivePage.Create([FilePath]).Data;
        MemoryMarshal.Cast<byte, int>(data)[field] = value;
        await Assert.That(() => DrivePage.Load(data, Root)).Throws<InvalidDataException>();
    }

    /// <summary>Checks paths outside the configured root and malformed directory prefixes.</summary>
    /// <param name="kind">Directory corruption scenario.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    public async Task Load_RejectsInvalidDirectory(int kind)
    {
        var data = DrivePage.Create([@"C:\Drive\AB\file.txt"]).Data;
        const int NullCase = 2;
        const int SegmentStart = 9;
        const int SegmentEnd = 10;
        var fields = MemoryMarshal.Cast<byte, int>(data.AsSpan(0, RecordBytes));
        var directory = MemoryMarshal.Cast<byte, char>(data.AsSpan(fields[3], fields[4] * sizeof(char)));
        switch (kind)
        {
            case 0:
            {
                directory[3] = 'X';
                break;
            }

            case 1:
            {
                directory[^1] = 'x';
                break;
            }

            case NullCase:
            {
                directory[SegmentStart] = '\0';
                break;
            }

            default:
            {
                directory[SegmentStart] = '.';
                directory[SegmentEnd] = '.';
                break;
            }
        }

        await Assert.That(() => DrivePage.Load(data, Root)).Throws<InvalidDataException>();
    }

    /// <summary>Checks malicious filename dot segments and characters.</summary>
    /// <param name="name">Malformed filename.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(".")]
    [Arguments("..")]
    [Arguments("a/b")]
    [Arguments("a\\b")]
    [Arguments("a:b")]
    [Arguments("a\0b")]
    public async Task Load_RejectsInvalidFilename(string name)
    {
        var data = DrivePage.Create([Prefix + new string('a', name.Length)]).Data;
        var fields = MemoryMarshal.Cast<byte, int>(data.AsSpan(0, RecordBytes));
        name.AsSpan().CopyTo(MemoryMarshal.Cast<byte, char>(data.AsSpan(fields[5], fields[6] * sizeof(char))));
        await Assert.That(() => DrivePage.Load(data, Root)).Throws<InvalidDataException>();
    }

    /// <summary>Checks combined directory and name bounds even when both slices separately fit.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Load_RejectsOverlongCombinedPath()
    {
        const int ExpandedBytes = 140_000;
        const int LongPartLength = 20_000;
        var data = DrivePage.Create([FilePath]).Data;
        Array.Resize(ref data, ExpandedBytes);
        var fields = MemoryMarshal.Cast<byte, int>(data.AsSpan(0, RecordBytes));
        fields[4] = LongPartLength;
        fields[6] = LongPartLength;
        await Assert.That(() => DrivePage.Load(data, Root)).Throws<InvalidDataException>();
    }

    /// <summary>Checks repeated misses allocate no query or candidate strings.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Search_MissesAllocateNoMemory()
    {
        const int Iterations = 100;
        var page = DrivePage.Create([FilePath, @"C:\Drive\other.txt"]);
        var matches = new List<string>(ResultLimit);
        page.Search("missing", matches, ResultLimit);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < Iterations; i++)
        {
            page.Search("missing", matches, ResultLimit);
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        await Assert.That(allocated).IsEqualTo(0);
    }
}
