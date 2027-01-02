// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.IO.Compression;
using System.IO.Enumeration;

namespace VeyloraRx.Windows;

/// <summary>Performs bounded-memory Windows file operations without replacing existing items.</summary>
public static partial class ExplorerFiles
{
    /// <summary>Bounds the shared uncompressed file transfer buffer.</summary>
    private const int ZipBufferBytes = 64 * 1024;

    /// <summary>Creates a ZIP from selected children, publishing it only after compression succeeds.</summary>
    /// <param name="directory">Existing parent of the selected items and destination archive.</param>
    /// <param name="name">Single archive name with an optional ZIP extension.</param>
    /// <param name="sources">Selected direct children, or an empty array for an empty archive.</param>
    /// <param name="token">Cancellation checked before filesystem access and between file chunks.</param>
    /// <exception cref="IOException">A destination exists, a source is outside the folder or compression fails.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static void CreateZip(string directory, string name, string[] sources, CancellationToken token) =>
        CreateZipTracked(directory, name, sources, new(token));

    /// <summary>Reports uncompressed bytes without measuring the tree before processing.</summary>
    /// <param name="directory">Destination folder.</param>
    /// <param name="name">Archive name.</param>
    /// <param name="sources">Selected entries.</param>
    /// <param name="meter">Shared progress and cancellation.</param>
    /// <exception cref="IOException">The archive name already exists.</exception>
    internal static void CreateZipTracked(string directory, string name, string[] sources, TransferMeter meter)
    {
        var token = meter.Token;
        const string Extension = ".zip";
        token.ThrowIfCancellationRequested();
        ValidateName(name);
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        CheckEntry(File.GetAttributes(root), root);
        var leaf = name.EndsWith(Extension, StringComparison.OrdinalIgnoreCase) ? name : name + Extension;
        var target = Path.Join(root, leaf);
        if (Path.Exists(target))
        {
            throw new IOException("An item already has this archive name.");
        }

        var selected = CaptureZipSources(root, sources, token);
        var staging = Path.Join(root, meter.StagingName ?? NewStagingName());
        WriteZip(staging, target, selected, meter);
    }

    /// <summary>Rejects duplicate paths, redirected items and sources outside the selected folder.</summary>
    /// <param name="root">Canonical source parent.</param>
    /// <param name="sources">Selected paths.</param>
    /// <param name="token">Operation lifetime.</param>
    /// <returns>Validated absolute paths in selection order, independent of subsequent caller changes.</returns>
    /// <exception cref="IOException">Sources are duplicated or outside the parent folder.</exception>
    internal static string[] CaptureZipSources(string root, string[] sources, CancellationToken token)
    {
        var selected = new string[sources.Length];
        var seen = sources.Length > 1 ? new HashSet<string>(sources.Length, StringComparer.OrdinalIgnoreCase) : null;
        for (var index = 0; index < sources.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            var path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(sources[index]));
            if (!Path.GetDirectoryName(path.AsSpan()).Equals(root, StringComparison.OrdinalIgnoreCase) || seen?.Add(path) == false)
            {
                throw new IOException("Select each item once from the current folder.");
            }

            ValidateName(Path.GetFileName(path));
            CheckEntry(File.GetAttributes(path), path);
            selected[index] = path;
        }

        return selected;
    }

    /// <summary>Preserves source modification times within the ZIP format's year bounds.</summary>
    /// <param name="archive">Archive being created.</param>
    /// <param name="modified">Local modification time of the opened file or directory.</param>
    /// <param name="entryName">Forward slash archive path.</param>
    /// <returns>The entry ready for streaming.</returns>
    internal static ZipArchiveEntry ZipEntry(ZipArchive archive, DateTime modified, string entryName)
    {
        const int FirstZipYear = 1980;
        const int LastZipYear = 2107;
        var entry = archive.CreateEntry(entryName, CompressionLevel.Fastest);
        if (modified.Year < FirstZipYear || modified.Year > LastZipYear)
        {
            var year = Math.Clamp(modified.Year, FirstZipYear, LastZipYear);
            entry.LastWriteTime = new(year, 1, 1, 0, 0, 0, TimeSpan.Zero);
        }
        else
        {
            entry.LastWriteTime = new(modified);
        }

        return entry;
    }

    /// <summary>Retains a uniquely named partial archive when writing cannot finish.</summary>
    /// <param name="staging">Exclusive staging path.</param>
    /// <param name="target">Final path to publish without replacement.</param>
    /// <param name="sources">Validated direct child paths.</param>
    /// <param name="meter">Transfer progress and lifetime.</param>
    /// <exception cref="IOException">Archive creation or publication failed and the partial file is retained.</exception>
    private static void WriteZip(string staging, string target, string[] sources, TransferMeter meter)
    {
        const int HeaderBufferBytes = 4096;
        var token = meter.Token;
        var buffer = ArrayPool<byte>.Shared.Rent(ZipBufferBytes);
        try
        {
            using (var output = new FileStream(staging, FileMode.CreateNew, FileAccess.Write, FileShare.None, HeaderBufferBytes, FileOptions.SequentialScan))
            {
                using (var archive = new ZipArchive(output, ZipArchiveMode.Create, true))
                {
                    foreach (var path in sources)
                    {
                        AppendZip(archive, path, Path.GetFileName(path), MaximumDepth, buffer, meter);
                        meter.CompleteItem();
                    }
                }

                output.Flush(true);
            }

            token.ThrowIfCancellationRequested();
            File.Move(staging, target, false);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            var message = $"Archive creation did not finish. Check for a partial archive at {staging}. {error.Message}";
            throw new IOException(message, error);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer, clearArray: true);
        }
    }

    /// <summary>Streams a selected item while retaining only the active directory chain.</summary>
    /// <param name="archive">Archive being created.</param>
    /// <param name="path">Current filesystem item.</param>
    /// <param name="entryName">Forward slash archive path.</param>
    /// <param name="remaining">Remaining directory depth.</param>
    /// <param name="buffer">Shared transfer buffer.</param>
    /// <param name="meter">Transfer progress and lifetime.</param>
    /// <exception cref="NotSupportedException">The traversal depth exceeds its bound.</exception>
    private static void AppendZip(ZipArchive archive, string path, string entryName, int remaining, byte[] buffer, TransferMeter meter)
    {
        meter.Token.ThrowIfCancellationRequested();
        var attributes = File.GetAttributes(path);
        CheckEntry(attributes, path);
        if ((attributes & FileAttributes.Directory) == 0)
        {
            ZipFile(archive, path, entryName, buffer, meter);
            return;
        }

        if (remaining == 0)
        {
            throw new NotSupportedException("Use Windows Explorer to compress folders deeper than 128 levels.");
        }

        _ = ZipEntry(archive, File.GetLastWriteTime(path), entryName + '/');
        var entries = new FileSystemEnumerable<string>(path, static (ref FileSystemEntry entry) => entry.ToFullPath(), TreeOptions);
        foreach (var child in entries)
        {
            var leaf = Path.GetFileName(child);
            ValidateName(leaf);
            AppendZip(archive, child, entryName + '/' + leaf, remaining - 1, buffer, meter);
        }
    }

    /// <summary>Compresses a file with a bounded reusable buffer and frequent cancellation checks.</summary>
    /// <param name="archive">Archive being created.</param>
    /// <param name="path">Source file.</param>
    /// <param name="entryName">Forward slash archive path.</param>
    /// <param name="buffer">Shared transfer buffer.</param>
    /// <param name="meter">Transfer progress and lifetime.</param>
    private static void ZipFile(ZipArchive archive, string path, string entryName, byte[] buffer, TransferMeter meter)
    {
        var token = meter.Token;
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.SequentialScan);
        using var output = ZipEntry(archive, File.GetLastWriteTime(input.SafeFileHandle), entryName).Open();
        while (true)
        {
            token.ThrowIfCancellationRequested();
            var read = input.Read(buffer.AsSpan(0, ZipBufferBytes));
            if (read == 0)
            {
                return;
            }

            output.Write(buffer.AsSpan(0, read));
            meter.Advance(read);
        }
    }
}
