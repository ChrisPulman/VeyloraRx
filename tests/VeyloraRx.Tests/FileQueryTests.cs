// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Tests;

/// <summary>Verifies explicit file search operators.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Private metadata and content fixture.</summary>
    private const string QuerySampleName = "sample.txt";

    /// <summary>Ordinary expressions preserve the original filename search.</summary>
    /// <param name="query">Ordinary query.</param>
    /// <returns>The asynchronous assertion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("word")]
    [Arguments("  unknown:value ")]
    public async Task OrdinaryFileQuery(string query) => await Assert.That(FileQuery.Parse(query)).IsNull();

    /// <summary>Path predicates compose with quoted and bare filename conditions.</summary>
    /// <param name="query">Explicit expression.</param>
    /// <param name="expected">Expected matching state.</param>
    /// <returns>The asynchronous assertion.</returns>
    [Test]
    [Arguments("name:\"my report\" report path:Folder ext:.TXT", true)]
    [Arguments("name:missing", false)]
    [Arguments("path:missing", false)]
    [Arguments("ext:md", false)]
    [Arguments("ext:txt name:report r", true)]
    [Arguments("name:report unknown:value", false)]
    [Arguments("name:\"my report", true)]
    public async Task FileQueryNames(string query, bool expected)
    {
        var parsed = FileQuery.Parse(query)!;
        await Assert.That(parsed.Matches(Path.Combine("Folder", "my report.txt"), CancellationToken.None)).IsEqualTo(expected);
        await Assert.That(parsed.ReadsContent).IsFalse();
    }

    /// <summary>Filename prefilters retain selective extensions and flag content access.</summary>
    /// <returns>The asynchronous assertion.</returns>
    [Test]
    public async Task FileQueryPrefilter()
    {
        await Assert.That(FileQuery.Parse("ext:txt")!.Name).IsEqualTo(".txt");
        await Assert.That(FileQuery.Parse("content:needle")!.Name).IsEqualTo(string.Empty);
        await Assert.That(FileQuery.Parse("name:report content:needle")!.ReadsContent).IsTrue();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await Assert.That(() => FileQuery.Parse("name:report")!.Matches("report.txt", cancelled.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Byte comparisons and metadata failures are handled without reading content.</summary>
    /// <param name="query">Comparison.</param>
    /// <param name="expected">Expected result for a one KiB file.</param>
    /// <returns>The asynchronous assertion.</returns>
    [Test]
    [Arguments("size:1024", true)]
    [Arguments("size:=1KB", true)]
    [Arguments("size:>1023", true)]
    [Arguments("size:>=1024", true)]
    [Arguments("size:<1025", true)]
    [Arguments("size:<=1024", true)]
    [Arguments("size:>1MB", false)]
    [Arguments("size:>1024", false)]
    [Arguments("size:>=1025", false)]
    [Arguments("size:<1024", false)]
    [Arguments("size:<=1023", false)]
    [Arguments("size:==1024", false)]
    [Arguments("size:abc", false)]
    [Arguments("size:9223372036854775807MB", false)]
    [Arguments("modified:>=2020-01-01", true)]
    [Arguments("modified:<2019-01-01", false)]
    [Arguments("modified:garbage", false)]
    [Arguments("size:1024 modified:=2024-01-01T00:00:00Z", true)]
    public async Task FileQueryMetadata(string query, bool expected)
    {
        using var root = new SessionRoot();
        const int SampleBytes = 1024;
        const int SampleYear = 2024;
        var path = Path.Combine(root.Path, QuerySampleName);
        await File.WriteAllBytesAsync(path, new byte[SampleBytes]);
        File.SetLastWriteTimeUtc(path, new(SampleYear, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        await Assert.That(FileQuery.Parse(query)!.Matches(path, CancellationToken.None)).IsEqualTo(expected);
    }

    /// <summary>Missing, invalid and offline candidates fail safely.</summary>
    /// <returns>The asynchronous assertion.</returns>
    [Test]
    public async Task FileQueryUnavailable()
    {
        using var root = new SessionRoot();
        var query = FileQuery.Parse("size:0")!;
        var path = Path.Combine(root.Path, QuerySampleName);
        await Assert.That(query.Matches(path, CancellationToken.None)).IsFalse();
        await Assert.That(query.Matches("\0", CancellationToken.None)).IsFalse();
        await File.WriteAllTextAsync(path, string.Empty);
        File.SetAttributes(path, FileAttributes.Offline);
        try
        {
            await Assert.That(query.Matches(path, CancellationToken.None)).IsFalse();
        }
        finally
        {
            File.SetAttributes(path, FileAttributes.Normal);
        }
    }

    /// <summary>Literal text predicates combine with cheap filters.</summary>
    /// <returns>The asynchronous assertion.</returns>
    [Test]
    public async Task FileQueryContent()
    {
        using var root = new SessionRoot();
        var path = Path.Combine(root.Path, QuerySampleName);
        await File.WriteAllTextAsync(path, "a needle and a second phrase");
        await Assert.That(FileQuery.Parse("ext:txt content:needle content:\"second phrase\"")!.Matches(path, CancellationToken.None)).IsTrue();
        await Assert.That(FileQuery.Parse("content:missing")!.Matches(path, CancellationToken.None)).IsFalse();
    }
}
