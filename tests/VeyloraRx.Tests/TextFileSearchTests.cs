// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace VeyloraRx.Tests;

/// <summary>Exercises local content search with private temporary fixtures.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Private text fixture name.</summary>
    private const string TextFixture = "text.txt";

    /// <summary>Literal placed after multiple read blocks.</summary>
    private const string TextTarget = "target";

    /// <summary>Prefix ending just before the decoder block boundary.</summary>
    private const int TextBoundary = 4094;

    /// <summary>Literal exceeding the decoder block length.</summary>
    private const int LongLiteral = 5000;

    /// <summary>Prefix requiring multiple decoder reads.</summary>
    private const int TextPrefix = 12_000;

    /// <summary>Second read checkpoint.</summary>
    private const int SecondCheckpoint = 2;

    /// <summary>Rejects supersession after opening a file and before starting the first read.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task TextFileSearchReplacedAtOpen()
    {
        using var root = new SessionRoot();
        var path = Path.Join(root.Path, TextFixture);
        await File.WriteAllTextAsync(path, TextTarget);
        var calls = 0;
        await Assert.That(TextFileSearch.Contains(path, TextTarget, () => Interlocked.Increment(ref calls) > SecondCheckpoint, CancellationToken.None)).IsFalse();
    }

    /// <summary>Finds case-insensitive literals across decoder read boundaries.</summary>
    /// <param name="encoding">The fixture encoding.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments("utf8")]
    [Arguments("utf16")]
    [Arguments("utf16be")]
    [Arguments("utf32")]
    [Arguments("utf32be")]
    public async Task TextFileSearchEncoding(string encoding)
    {
        using var root = new SessionRoot();
        var path = Path.Join(root.Path, TextFixture);
        var format = encoding switch
        {
            "utf32" => Encoding.UTF32,
            "utf32be" => new UTF32Encoding(true, true),
            "utf16" => Encoding.Unicode,
            "utf16be" => Encoding.BigEndianUnicode,
            _ => Encoding.UTF8,
        };
        await File.WriteAllTextAsync(path, $"{new string('x', TextBoundary)}Reactive text", format);
        await Assert.That(TextFileSearch.Contains(path, "REACTIVE", CancellationToken.None)).IsTrue();
        await Assert.That(TextFileSearch.Contains(path, "absent", CancellationToken.None)).IsFalse();
        await Assert.That(TextFileSearch.Contains(path, "x", CancellationToken.None)).IsTrue();
        await Assert.That(TextFileSearch.Contains(path, new('x', LongLiteral), CancellationToken.None)).IsFalse();
    }

    /// <summary>Searches unordered terms across chunks, including a split UTF-8 scalar.</summary>
    /// <returns>The asynchronous assertion.</returns>
    [Test]
    public async Task TextFileSearchSinglePass()
    {
        // Before metadata, open and scan, three reads including EOF and three block transitions.
        const int Checkpoints = 9;
        using var root = new SessionRoot();
        var path = Path.Join(root.Path, TextFixture);
        var prefix = new string('x', TextBoundary);
        var suffix = new string('z', TextPrefix);
        await File.WriteAllTextAsync(path, $"{prefix}🌍welcome {suffix} LAST");
        var query = FileQuery.Parse("content:last content:🌍welcome content:WELCOME content:LAST")!;
        var checkpoints = 0;
        bool Obsolete()
        {
            checkpoints++;
            return checkpoints > Checkpoints;
        }

        await Assert.That(query.Matches(path, Obsolete, CancellationToken.None)).IsTrue();
        await Assert.That(checkpoints).IsEqualTo(Checkpoints);
        await Assert.That(FileQuery.Parse("content:welcome content:absent")!.Matches(path, CancellationToken.None)).IsFalse();
        await Assert.That(TextFileSearch.Contains(path, new('z', LongLiteral), CancellationToken.None)).IsTrue();
        await Assert.That(TextFileSearch.ContainsAll(path, [], static () => false, CancellationToken.None)).IsFalse();
        await Assert.That(TextFileSearch.ContainsAll(path, ["x"], static () => true, CancellationToken.None)).IsFalse();
    }

    /// <summary>Handles large literal sets without unbounded stack growth and rejects malformed terminal sequences.</summary>
    /// <returns>The asynchronous assertion.</returns>
    [Test]
    public async Task TextFileSearchManyTerms()
    {
        const int LargeSet = 257;
        using var root = new SessionRoot();
        var path = Path.Join(root.Path, TextFixture);
        var terms = new string[LargeSet];
        Array.Fill(terms, TextTarget);
        await File.WriteAllTextAsync(path, TextTarget);
        await Assert.That(TextFileSearch.ContainsAll(path, terms, static () => false, CancellationToken.None)).IsTrue();
        terms[^1] = string.Empty;
        await Assert.That(TextFileSearch.ContainsAll(path, terms, static () => false, CancellationToken.None)).IsFalse();
        File.WriteAllBytes(path, [0xEF, 0xBB, 0xBF, 0x61, 0xF0, 0x9F]);
        await Assert.That(TextFileSearch.Contains(path, "a", CancellationToken.None)).IsFalse();
    }

    /// <summary>Checks a split scalar across two read-ahead windows and bounds warm per-file allocations.</summary>
    /// <returns>The asynchronous assertion.</returns>
    [Test]
    public async Task TextFileSearchReadAhead()
    {
        const int Window = 32 * 1024;
        const int Budget = 1024;
        const int Iterations = 16;
        using var root = new SessionRoot();
        var path = Path.Join(root.Path, TextFixture);
        var prefix = new string('a', Window + TextBoundary);
        await File.WriteAllTextAsync(path, $"{prefix}🌍boundary {new string('z', Window)} end");
        var query = FileQuery.Parse("content:end content:🌍boundary content:aaaa")!;
        var matched = query.Matches(path, CancellationToken.None);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < Iterations; i++)
        {
            matched &= query.Matches(path, CancellationToken.None);
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        await Assert.That(matched).IsTrue();
        await Assert.That(allocated).IsLessThan(Budget * Iterations);
        await File.WriteAllTextAsync(path, new string('x', Window));
        await Assert.That(TextFileSearch.Contains(path, TextTarget, CancellationToken.None)).IsFalse();
    }

    /// <summary>Skips binary, absent, empty, unavailable and locked candidates.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task TextFileSearchUnavailable()
    {
        using var root = new SessionRoot();
        var path = Path.Join(root.Path, TextFixture);
        await Assert.That(TextFileSearch.Contains(path, "text", CancellationToken.None)).IsFalse();
        await Assert.That(TextFileSearch.Contains(root.Path, "text", CancellationToken.None)).IsFalse();
        File.WriteAllBytes(path, [0, 1, SecondCheckpoint]);
        await Assert.That(TextFileSearch.Contains(path, "text", CancellationToken.None)).IsFalse();
        File.WriteAllBytes(path, [0xFF, 0xFF, 0xFF]);
        await Assert.That(TextFileSearch.Contains(path, "text", CancellationToken.None)).IsFalse();
        await File.WriteAllTextAsync(path, string.Empty);
        await Assert.That(TextFileSearch.Contains(path, "text", CancellationToken.None)).IsFalse();
        await Assert.That(TextFileSearch.Contains(path, string.Empty, CancellationToken.None)).IsFalse();
        await using var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
        await Assert.That(TextFileSearch.Contains(path, "text", CancellationToken.None)).IsFalse();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await Assert.That(() => TextFileSearch.Contains(path, "text", cancelled.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Stops a long content read when a new search arrives.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task TextFileSearchSuperseded()
    {
        using var root = new SessionRoot();
        var path = Path.Join(root.Path, TextFixture);
        await File.WriteAllTextAsync(path, $"{new string('x', TextPrefix)}{TextTarget}");
        var checkpoints = 0;
        bool Obsolete()
        {
            checkpoints++;
            return checkpoints > 1;
        }

        await Assert.That(TextFileSearch.Contains(path, TextTarget, Obsolete, CancellationToken.None)).IsFalse();
        await Assert.That(checkpoints).IsEqualTo(SecondCheckpoint);
        await Assert.That(TextFileSearch.Contains(path, TextTarget, CancellationToken.None)).IsTrue();
        using var lifetime = new CancellationTokenSource();
        bool CancelRead()
        {
            lifetime.Cancel();
            return false;
        }

        await Assert.That(() => TextFileSearch.Contains(path, TextTarget, CancelRead, lifetime.Token)).Throws<OperationCanceledException>();
    }
}
