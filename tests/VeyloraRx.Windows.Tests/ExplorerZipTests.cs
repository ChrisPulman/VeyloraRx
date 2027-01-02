// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;

namespace VeyloraRx.Windows.Tests;

/// <summary>Checks ZIP creation against isolated, explicitly owned file fixtures.</summary>
public sealed class ExplorerZipTests
{
    /// <summary>Identifies directories owned exclusively by these tests.</summary>
    private const string Prefix = "VeyloraRxZip-";

    /// <summary>Names the source document.</summary>
    private const string Document = "notes.txt";

    /// <summary>Names the compressed result.</summary>
    private const string Archive = "selected.zip";

    /// <summary>Finds retained staging files owned by this test fixture.</summary>
    private const string Partials = "*.partial";

    /// <summary>Supplies source contents that must survive compression unchanged.</summary>
    private const string Contents = "Retain the original document, including Unicode π.";

    /// <summary>Freezes validated full paths without changing the caller's selection.</summary>
    /// <returns>Assertions on canonical names and selection ownership.</returns>
    [Test]
    public async Task CapturesValidatedSourcesOnce()
    {
        var root = Directory.CreateTempSubdirectory(Prefix);
        try
        {
            var folder = root.CreateSubdirectory("child");
            var document = Path.Join(root.FullName, Document);
            await File.WriteAllTextAsync(document, Contents);
            var original = Path.Join(root.FullName, ".", Document);
            string[] selection = [folder.FullName + Path.DirectorySeparatorChar, original];
            var captured = ExplorerFiles.CaptureZipSources(root.FullName, selection, CancellationToken.None);
            await Assert.That(selection[1]).IsEqualTo(original);
            selection[1] = root.FullName;
            await Assert.That(captured[0]).IsEqualTo(folder.FullName);
            await Assert.That(captured[1]).IsEqualTo(document);
            await Assert.That(() => ExplorerFiles.CaptureZipSources(root.FullName, [document, original], CancellationToken.None)).Throws<IOException>();
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Writes enough directory records for ZIP64 without creating a large physical tree.</summary>
    /// <returns>Assertions on the completed archive and its last entry.</returns>
    [Test]
    [NotInParallel]
    public async Task WritesLargeDirectoryWithAutomaticZip64()
    {
        const int Count = 100_001;
        const int PrefixLength = 84;
        var prefix = new string('x', PrefixLength);
        var root = Directory.CreateTempSubdirectory(Prefix);
        try
        {
            var destination = Path.Join(root.FullName, Archive);
            var modified = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Local);
            await using (var output = await ZipFile.OpenAsync(destination, ZipArchiveMode.Create))
            {
                for (var index = 0; index < Count; index++)
                {
                    _ = ExplorerFiles.ZipEntry(output, modified, $"{prefix}{index}/");
                }
            }

            await using var zip = await ZipFile.OpenReadAsync(destination);
            await Assert.That(zip.Entries.Count).IsEqualTo(Count);
            await Assert.That(zip.Entries[^1].FullName).IsEqualTo($"{prefix}{Count - 1}/");
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Preserves representable modification years and clamps timestamps to ZIP's date range.</summary>
    /// <param name="year">The source modification year.</param>
    /// <param name="expected">The archived modification year.</param>
    /// <returns>Assertions for the archive member timestamp.</returns>
    [Test]
    [Arguments(1970, 1980)]
    [Arguments(2026, 2026)]
    [Arguments(2200, 2107)]
    public async Task BoundsZipTimestamps(int year, int expected)
    {
        var root = Directory.CreateTempSubdirectory(Prefix);
        try
        {
            var document = Path.Join(root.FullName, Document);
            await File.WriteAllTextAsync(document, Contents);
            File.SetLastWriteTime(document, new(year, 1, 1, 0, 0, 0, DateTimeKind.Local));
            ExplorerFiles.CreateZip(root.FullName, Archive, [document], CancellationToken.None);
            await using var archive = await ZipFile.OpenReadAsync(Path.Join(root.FullName, Archive));
            await Assert.That(archive.GetEntry(Document)!.LastWriteTime.Year).IsEqualTo(expected);
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Preserves selected files, hidden children and empty directories in one archive.</summary>
    /// <returns>Assertions after reading the ZIP contents.</returns>
    [Test]
    public async Task CreatesSelectedTree()
    {
        var root = Directory.CreateTempSubdirectory(Prefix);
        try
        {
            var document = Path.Join(root.FullName, Document);
            await File.WriteAllTextAsync(document, Contents);
            var folder = root.CreateSubdirectory("folder");
            _ = folder.CreateSubdirectory("empty");
            var nested = Path.Join(folder.FullName, Document);
            await File.WriteAllTextAsync(nested, Contents);
            File.SetAttributes(nested, FileAttributes.Hidden);
            ExplorerFiles.CreateZip(root.FullName, Archive, [document, folder.FullName], CancellationToken.None);
            await using var archive = await ZipFile.OpenReadAsync(Path.Join(root.FullName, Archive));
            await Assert.That(archive.GetEntry(Document)).IsNotNull();
            await Assert.That(archive.GetEntry("folder/empty/")).IsNotNull();
            await Assert.That(await ReadEntry(archive, Document)).IsEqualTo(Contents);
            await Assert.That(await ReadEntry(archive, $"folder/{Document}")).IsEqualTo(Contents);
            await Assert.That(await File.ReadAllTextAsync(document)).IsEqualTo(Contents);
            await Assert.That(await File.ReadAllTextAsync(nested)).IsEqualTo(Contents);
            await Assert.That(Directory.GetFiles(root.FullName, Partials).Length).IsEqualTo(0);
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Allows empty archives and respects an existing ZIP extension regardless of case.</summary>
    /// <returns>Assertions against completed empty archives.</returns>
    [Test]
    public async Task CreatesEmptyArchives()
    {
        var root = Directory.CreateTempSubdirectory(Prefix);
        try
        {
            ExplorerFiles.CreateZip(root.FullName, "empty", [], CancellationToken.None);
            ExplorerFiles.CreateZip(root.FullName, "upper.ZIP", [], CancellationToken.None);
            await using var empty = await ZipFile.OpenReadAsync(Path.Join(root.FullName, "empty.zip"));
            await using var upper = await ZipFile.OpenReadAsync(Path.Join(root.FullName, "upper.ZIP"));
            await Assert.That(empty.Entries.Count).IsEqualTo(0);
            await Assert.That(upper.Entries.Count).IsEqualTo(0);
            await Assert.That(File.Exists(Path.Join(root.FullName, "upper.ZIP.zip"))).IsFalse();
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Writes multiple transfer chunks and preserves zero-length entries.</summary>
    /// <returns>Assertions after streaming the resulting archive.</returns>
    [Test]
    public async Task StreamsLargeAndEmptyFiles()
    {
        const int Length = 150_001;
        var root = Directory.CreateTempSubdirectory(Prefix);
        try
        {
            var bytes = new byte[Length];
            for (var index = 0; index < bytes.Length; index++)
            {
                bytes[index] = (byte)index;
            }

            var source = Path.Join(root.FullName, Document);
            var empty = Path.Join(root.FullName, "empty.txt");
            await File.WriteAllBytesAsync(source, bytes);
            await File.WriteAllBytesAsync(empty, []);
            ExplorerFiles.CreateZip(root.FullName, Archive, [source, empty], CancellationToken.None);
            await using var archive = await ZipFile.OpenReadAsync(Path.Join(root.FullName, Archive));
            await using var stream = await archive.GetEntry(Document)!.OpenAsync();
            await using var restored = new MemoryStream();
            await stream.CopyToAsync(restored);
            await Assert.That(restored.ToArray().AsSpan().SequenceEqual(bytes)).IsTrue();
            await Assert.That(archive.GetEntry("empty.txt")!.Length).IsEqualTo(0L);
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Rejects invalid archive names and sources outside the selected folder.</summary>
    /// <returns>Assertions for validation failures.</returns>
    [Test]
    public async Task RejectsInvalidRequests()
    {
        var root = Directory.CreateTempSubdirectory(Prefix);
        try
        {
            await Assert.That(() => ExplorerFiles.CreateZip(root.FullName, "../escape", [], CancellationToken.None)).Throws<ArgumentException>();
            await Assert.That(() => ExplorerFiles.CreateZip(root.FullName, string.Empty, [], CancellationToken.None)).Throws<ArgumentException>();
            await Assert.That(() => ExplorerFiles.CreateZip(root.FullName, Archive, [root.FullName], CancellationToken.None)).Throws<IOException>();
            var folder = root.CreateSubdirectory("nested");
            var nested = Path.Join(folder.FullName, Document);
            await File.WriteAllTextAsync(nested, Contents);
            await Assert.That(() => ExplorerFiles.CreateZip(root.FullName, Archive, [nested], CancellationToken.None)).Throws<IOException>();
            await Assert.That(() => ExplorerFiles.CreateZip(folder.FullName, Archive, [nested, nested], CancellationToken.None)).Throws<IOException>();
            await Assert.That(() => ExplorerFiles.CreateZip(root.FullName, Archive, [Path.Join(root.FullName, "missing")], CancellationToken.None)).Throws<FileNotFoundException>();
            await Assert.That(Directory.GetFiles(root.FullName, Archive).Length).IsEqualTo(0);
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Bounds traversal while retaining the explicitly reported partial output.</summary>
    /// <returns>Assertions on a directory tree deeper than the supported traversal bound.</returns>
    [Test]
    public async Task RetainsPartialAtDepthLimit()
    {
        const int Depth = 128;
        var root = Directory.CreateTempSubdirectory(Prefix);
        try
        {
            var source = root.CreateSubdirectory("tree");
            var deepest = source;
            for (var level = 0; level < Depth; level++)
            {
                deepest = deepest.CreateSubdirectory("d");
            }

            await Assert.That(() => ExplorerFiles.CreateZip(root.FullName, Archive, [source.FullName], CancellationToken.None)).Throws<IOException>();
            await Assert.That(File.Exists(Path.Join(root.FullName, Archive))).IsFalse();
            await Assert.That(Directory.GetFiles(root.FullName, Partials).Length).IsEqualTo(1);
            await Assert.That(Directory.Exists(deepest.FullName)).IsTrue();
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Preserves an existing output and honors cancellation before opening any source.</summary>
    /// <returns>Assertions for replacement and cancellation.</returns>
    [Test]
    public async Task RefusesReplacementAndPrecancelledWork()
    {
        var root = Directory.CreateTempSubdirectory(Prefix);
        try
        {
            var destination = Path.Join(root.FullName, Archive);
            await File.WriteAllTextAsync(destination, Contents);
            await Assert.That(() => ExplorerFiles.CreateZip(root.FullName, Archive, [], CancellationToken.None)).Throws<IOException>();
            await Assert.That(await File.ReadAllTextAsync(destination)).IsEqualTo(Contents);
            using var cancellation = new CancellationTokenSource();
            await cancellation.CancelAsync();
            await Assert.That(() => ExplorerFiles.CreateZip(root.FullName, "cancelled", ["missing"], cancellation.Token)).Throws<OperationCanceledException>();
            await Assert.That(File.Exists(Path.Join(root.FullName, "cancelled.zip"))).IsFalse();
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Retains an incomplete staging archive when a selected source cannot be read.</summary>
    /// <returns>Assertions for failure reporting and retained files.</returns>
    [Test]
    public async Task RetainsPartialAfterReadFailure()
    {
        var root = Directory.CreateTempSubdirectory(Prefix);
        try
        {
            var document = Path.Join(root.FullName, Document);
            await File.WriteAllTextAsync(document, Contents);
            await using (var locked = new FileStream(document, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                await Assert.That(() => ExplorerFiles.CreateZip(root.FullName, Archive, [document], CancellationToken.None)).Throws<IOException>();
            }

            await Assert.That(File.Exists(Path.Join(root.FullName, Archive))).IsFalse();
            await Assert.That(Directory.GetFiles(root.FullName, Partials).Length).IsEqualTo(1);
            await Assert.That(await File.ReadAllTextAsync(document)).IsEqualTo(Contents);
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Reads a textual archive member without extracting to disk.</summary>
    /// <param name="archive">The completed archive.</param>
    /// <param name="name">The slash-separated member name.</param>
    /// <returns>Uncompressed text.</returns>
    private static async Task<string> ReadEntry(ZipArchive archive, string name)
    {
        await using var stream = await archive.GetEntry(name)!.OpenAsync();
        using var reader = new StreamReader(stream);
        return await reader.ReadToEndAsync();
    }
}
