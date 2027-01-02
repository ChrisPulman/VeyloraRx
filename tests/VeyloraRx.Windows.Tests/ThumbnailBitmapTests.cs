// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace VeyloraRx.Windows.Tests;

/// <summary>Verifies thumbnail bitmap and icon ownership across the native boundary.</summary>
public sealed partial class ThumbnailBitmapTests
{
    /// <summary>A small valid bitmap dimension.</summary>
    private const int Pixels = 16;

    /// <summary>A dimension exceeding the thumbnail limit.</summary>
    private const int TooLarge = 257;

    /// <summary>Converts an owned bitmap to an independent icon and releases the bitmap.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task OwnedBitmapBecomesValidIcon()
    {
        var (created, released, valid) = ConvertBitmap(Pixels, Pixels);
        await Assert.That(created).IsTrue();
        await Assert.That(released).IsTrue();
        await Assert.That(valid).IsTrue();
    }

    /// <summary>Rejects excessive dimensions and releases the rejected bitmap.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task OversizedBitmapsAreReleased()
    {
        var wide = ConvertBitmap(TooLarge, 1);
        var tall = ConvertBitmap(1, TooLarge);
        await Assert.That(wide.Created && tall.Created).IsTrue();
        await Assert.That(wide.Released && tall.Released).IsTrue();
        await Assert.That(wide.Valid || tall.Valid).IsFalse();
    }

    /// <summary>Returns no icon for a missing bitmap.</summary>
    /// <returns>The asynchronous assertion.</returns>
    [Test]
    public async Task NullBitmapReturnsNoIcon()
    {
        await Assert.That(CachedThumbnail.TakeBitmap(0)).IsEqualTo((nint)0);
        await Assert.That(CachedThumbnail.TakeResult(-1, 0)).IsEqualTo((nint)0);
    }

    /// <summary>Exercises real shell binding, an uncached file and registered icon fallback.</summary>
    /// <param name="suffix">File type for the preview request.</param>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    [Arguments(".png")]
    [Arguments(".pdf")]
    [Arguments(".cr3")]
    public async Task UncachedThumbnailFallsBack(string suffix)
    {
        const int Preview = 48;
        var api = new ApplicationIconApi();
        var path = Path.Combine(Path.GetTempPath(), $"VeyloraRx-{Guid.NewGuid():N}{suffix}");
        await Assert.That(CachedThumbnail.Read(path, Preview)).IsEqualTo((nint)0);
        await using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.DeleteOnClose);
        await Assert.That(CachedThumbnail.Read(path, Preview)).IsEqualTo((nint)0);
        using var icon = new ApplicationIcon(api.FileIcon(path, Preview), api.Release);
        await Assert.That(icon.IsInvalid).IsFalse();
    }

    /// <summary>Resolves an association key without requiring a backing file.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task AssociationIconUsesOnlyKnownSuffixes()
    {
        var api = new ApplicationIconApi();
        using var icon = new ApplicationIcon(api.FileIcon(".png", Pixels), api.Release);
        await Assert.That(icon.IsInvalid).IsFalse();
        using var text = new ApplicationIcon(api.FileIcon(".TXT", Pixels), api.Release);
        await Assert.That(text.IsInvalid).IsFalse();
        const int Oversized = 256;
        using var generic = new ApplicationIcon(ApplicationIconApi.TypeIcon(new string('x', Oversized), Pixels), api.Release);
        await Assert.That(generic.IsInvalid).IsFalse();
        using var audio = new ApplicationIcon(api.FileIcon(".MP3", Pixels), api.Release);
        await Assert.That(audio.IsInvalid).IsFalse();
        using var folder = new ApplicationIcon(api.FileIcon(ApplicationIconApi.FolderKey, Pixels), api.Release);
        await Assert.That(folder.IsInvalid).IsFalse();
        await Assert.That(api.FileIcon(".unknown", Pixels)).IsEqualTo((nint)0);
    }

    /// <summary>Limits cache requests to supported local media without cloud recall.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task ThumbnailRequestPolicy()
    {
        const int Preview = 48;
        const string Picture = ".JpG";
        const FileAttributes Recall = (FileAttributes)0x00400000;
        await Assert.That(CachedThumbnail.Eligible(Picture, FileAttributes.Normal, Preview)).IsTrue();
        await Assert.That(CachedThumbnail.Eligible(Picture, FileAttributes.Normal, Pixels)).IsFalse();
        await Assert.That(CachedThumbnail.Eligible(Picture, FileAttributes.Normal, TooLarge)).IsFalse();
        await Assert.That(CachedThumbnail.Eligible(".exe", FileAttributes.Normal, Preview)).IsFalse();
        foreach (var flags in new[] { FileAttributes.Offline, FileAttributes.Directory, FileAttributes.ReparsePoint, Recall })
        {
            await Assert.That(CachedThumbnail.Eligible(Picture, flags, Preview)).IsFalse();
        }
    }

    /// <summary>Accepts common video formats under the same size and locality restrictions as images.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task VideoThumbnailRequestPolicy()
    {
        const int Preview = 48;
        const int Maximum = 256;
        const FileAttributes RecallOnOpen = (FileAttributes)0x00040000;
        const FileAttributes RecallOnDataAccess = (FileAttributes)0x00400000;
        foreach (var extension in new[] { ".mp4", ".M4V", ".mov", ".avi", ".wmv", ".mkv", ".webm", ".mpeg", ".mpg" })
        {
            await Assert.That(CachedThumbnail.Eligible(extension, FileAttributes.Normal, Preview)).IsTrue();
            await Assert.That(CachedThumbnail.Eligible(extension, FileAttributes.Normal, Maximum)).IsTrue();
            await Assert.That(CachedThumbnail.Eligible(extension, FileAttributes.Normal, Preview - 1)).IsFalse();
            await Assert.That(CachedThumbnail.Eligible(extension, FileAttributes.Normal, TooLarge)).IsFalse();
            foreach (var flags in new[] { FileAttributes.Offline, FileAttributes.Directory, FileAttributes.ReparsePoint, RecallOnOpen, RecallOnDataAccess })
            {
                await Assert.That(CachedThumbnail.Eligible(extension, flags, Preview)).IsFalse();
            }
        }

        await Assert.That(CachedThumbnail.Eligible(".mp3.exe", FileAttributes.Normal, Preview)).IsFalse();
    }

    /// <summary>Applies preview size and locality restrictions to audio, documents and camera formats.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task AudioDocumentAndCameraThumbnailRequestPolicy()
    {
        const int Preview = 48;
        const int Maximum = 256;
        const FileAttributes RecallOnOpen = (FileAttributes)0x00040000;
        const FileAttributes RecallOnDataAccess = (FileAttributes)0x00400000;
        string[] extensions = [
            ".mp3", ".m4a", ".flac", ".wav", ".wma", ".aac", ".ogg", ".opus", ".aif", ".aiff",
            ".pdf", ".docx", ".xlsx", ".pptx", ".odt", ".ods", ".odp",
            ".dng", ".cr2", ".cr3", ".nef", ".arw", ".orf", ".rw2", ".raf", ".heif", ".jxl"];
        foreach (var extension in extensions)
        {
            await Assert.That(CachedThumbnail.Eligible(extension, FileAttributes.Normal, Preview)).IsTrue();
            await Assert.That(CachedThumbnail.Eligible(extension.ToUpperInvariant(), FileAttributes.Normal, Maximum)).IsTrue();
            await Assert.That(CachedThumbnail.Eligible(extension, FileAttributes.Normal, Preview - 1)).IsFalse();
            await Assert.That(CachedThumbnail.Eligible(extension, FileAttributes.Normal, TooLarge)).IsFalse();
            foreach (var flags in new[] { FileAttributes.Offline, FileAttributes.Directory, FileAttributes.ReparsePoint, RecallOnOpen, RecallOnDataAccess })
            {
                await Assert.That(CachedThumbnail.Eligible(extension, flags, Preview)).IsFalse();
            }
        }

        foreach (var extension in new[] { ".pdf.exe", ".heifx", ".jxlx" })
        {
            await Assert.That(CachedThumbnail.Eligible(extension, FileAttributes.Normal, Preview)).IsFalse();
        }
    }

    /// <summary>Keeps warmed thumbnail eligibility checks allocation-free for new formats.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task AudioDocumentAndCameraThumbnailEligibilityDoesNotAllocate()
    {
        const int Preview = 48;
        const int Iterations = 1024;
        string[] extensions = [
            ".mp3", ".m4a", ".flac", ".wav", ".wma", ".aac", ".ogg", ".opus", ".aif", ".aiff",
            ".pdf", ".docx", ".xlsx", ".pptx", ".odt", ".ods", ".odp",
            ".dng", ".cr2", ".cr3", ".nef", ".arw", ".orf", ".rw2", ".raf", ".heif", ".jxl"];
        var eligible = 0;
        foreach (var extension in extensions)
        {
            eligible += CachedThumbnail.Eligible(extension, FileAttributes.Normal, Preview) ? 1 : 0;
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < Iterations; i++)
        {
            foreach (var extension in extensions)
            {
                eligible += CachedThumbnail.Eligible(extension, FileAttributes.Normal, Preview) ? 1 : 0;
            }
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        await Assert.That(eligible).IsEqualTo(extensions.Length * (Iterations + 1));
        await Assert.That(allocated).IsEqualTo(0L);
    }

    /// <summary>Creates an opaque bitmap and transfers ownership to the thumbnail converter.</summary>
    /// <param name="width">Bitmap width.</param>
    /// <param name="height">Bitmap height.</param>
    /// <returns>Creation, bitmap release and icon copy observations.</returns>
    private static (bool Created, bool Released, bool Valid) ConvertBitmap(int width, int height)
    {
        const uint Opaque = 0xFF5577AA;
        const uint BitsPerPixel = 32;
        Span<uint> pixels = stackalloc uint[TooLarge];
        pixels.Fill(Opaque);
        var bitmap = NativeMethods.CreateBitmap(width, height, 1, BitsPerPixel, pixels);
        if (bitmap == 0)
        {
            return (false, false, false);
        }

        var transferred = false;
        try
        {
            var sourceValid = NativeMethods.GetBitmapBits(bitmap, sizeof(uint), out _) == sizeof(uint);
            var handle = CachedThumbnail.TakeResult(0, bitmap);
            transferred = true;
            _ = NativeMethods.GdiFlush();
            var released = NativeMethods.GetBitmapBits(bitmap, sizeof(uint), out _) == 0;
            var api = new ApplicationIconApi();
            using var icon = new ApplicationIcon(handle, api.Release);
            if (handle != 0 && ApplicationIconApi.ThumbnailOrType(handle, ".png", Pixels) != handle)
            {
                return (sourceValid, released, false);
            }

            var copy = api.Copy(handle, Pixels);
            if (copy != 0)
            {
                _ = api.Release(copy);
            }

            return (sourceValid, released, copy != 0);
        }
        finally
        {
            if (!transferred)
            {
                _ = NativeMethods.DeleteObject(bitmap);
            }
        }
    }

    /// <summary>Owns the test bitmap creation and validation calls.</summary>
    private static partial class NativeMethods
    {
        /// <summary>Creates a bitmap with supplied pixel values.</summary>
        /// <param name="width">Width in pixels.</param>
        /// <param name="height">Height in pixels.</param>
        /// <param name="planes">Color planes.</param>
        /// <param name="bitsPerPixel">Bits per pixel.</param>
        /// <param name="bits">Pixel buffer.</param>
        /// <returns>Owned bitmap handle.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("gdi32.dll")]
        internal static partial nint CreateBitmap(int width, int height, uint planes, uint bitsPerPixel, ReadOnlySpan<uint> bits);

        /// <summary>Completes batched GDI deletions before examining the source handle.</summary>
        /// <returns>Success flag.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("gdi32.dll")]
        internal static partial int GdiFlush();

        /// <summary>Checks whether a bitmap handle refers to an existing object.</summary>
        /// <param name="handle">GDI object.</param>
        /// <param name="bytes">Pixel buffer length.</param>
        /// <param name="pixel">First pixel of a valid bitmap.</param>
        /// <returns>Copied bytes or zero for an invalid handle.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("gdi32.dll")]
        internal static partial int GetBitmapBits(nint handle, int bytes, out uint pixel);

        /// <summary>Releases a bitmap if its ownership could not be transferred.</summary>
        /// <param name="handle">Owned GDI object.</param>
        /// <returns>Nonzero on success.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("gdi32.dll")]
        internal static partial int DeleteObject(nint handle);
    }
}
