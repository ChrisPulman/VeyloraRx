// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Runtime.InteropServices;

namespace VeyloraRx.Windows;

/// <summary>Reads existing Windows file previews on the bounded icon worker.</summary>
internal static unsafe partial class CachedThumbnail
{
    /// <summary>Minimum physical size for preview artwork.</summary>
    internal const int Minimum = 48;

    /// <summary>Maximum side of a preview accepted by the icon cache.</summary>
    internal const int Maximum = 256;

    /// <summary>Do not resolve paths through links or entries that can require cloud recall.</summary>
    internal const FileAttributes SkipPath = FileAttributes.ReparsePoint | FileAttributes.Offline | (FileAttributes)0x00440000;

    /// <summary>IShellItemImageFactory interface identifier.</summary>
    private static readonly Guid FactoryId = new("bcc18b79-ba16-442f-80c4-8a59c30c463b");

    /// <summary>File types eligible for a cache lookup.</summary>
    private static readonly FrozenSet<string> Formats = FrozenSet.ToFrozenSet(
        [".png", ".jpg", ".jpeg", ".gif", ".bmp", ".tif", ".tiff", ".webp", ".heic", ".avif",
         ".mp3", ".m4a", ".flac", ".wav", ".wma", ".aac", ".ogg", ".opus", ".aif", ".aiff",
         ".mp4", ".m4v", ".mov", ".avi", ".wmv", ".mkv", ".webm", ".mpeg", ".mpg",
         ".pdf", ".docx", ".xlsx", ".pptx", ".odt", ".ods", ".odp",
         ".dng", ".cr2", ".cr3", ".nef", ".arw", ".orf", ".rw2", ".raf", ".heif", ".jxl"],
        StringComparer.OrdinalIgnoreCase);

    /// <summary>Common formats that always use their installed association icon, even in large views.</summary>
    private static readonly FrozenSet<string> TypeOnly = FrozenSet.ToFrozenSet(
        [".txt", ".log", ".md", ".rtf", ".csv", ".tsv", ".ini", ".cfg", ".conf", ".config",
         ".json", ".jsonc", ".xml", ".yml", ".yaml", ".toml", ".html", ".htm", ".css", ".sql",
         ".cs", ".csproj", ".sln", ".slnx", ".props", ".targets", ".vb", ".fs", ".xaml", ".razor",
         ".js", ".jsx", ".ts", ".tsx", ".py", ".rs", ".go", ".java", ".c", ".cpp", ".h", ".hpp",
         ".zip", ".7z", ".tar", ".gz", ".rar", ".bz2", ".xz"],
        StringComparer.OrdinalIgnoreCase);

    /// <summary>Returns the shared association key without retaining arbitrary user suffixes.</summary>
    /// <param name="extension">File suffix including its dot.</param>
    /// <param name="includePreviews">Whether preview formats can use a type icon at this size.</param>
    /// <returns>The canonical suffix or null for an item requiring its own icon.</returns>
    internal static string? Association(ReadOnlySpan<char> extension, bool includePreviews = true)
    {
        if (TypeOnly.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(extension, out var key))
        {
            return key;
        }

        return includePreviews && Formats.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(extension, out key) ? key : null;
    }

    /// <summary>Rejects small requests, cloud recall and unsupported targets before entering COM.</summary>
    /// <param name="extension">File suffix including the dot.</param>
    /// <param name="attributes">Verified local entry attributes.</param>
    /// <param name="pixels">Requested physical icon size.</param>
    /// <returns>Whether to consult the thumbnail cache.</returns>
    internal static bool Eligible(ReadOnlySpan<char> extension, FileAttributes attributes, int pixels)
    {
        const FileAttributes Skip = FileAttributes.Directory | SkipPath;
        return pixels is >= Minimum and <= Maximum && (attributes & Skip) == 0
            && Formats.GetAlternateLookup<ReadOnlySpan<char>>().Contains(extension);
    }

    /// <summary>Queries IShellItemImageFactory without requesting extraction or shell icon fallback.</summary>
    /// <param name="path">Previously validated ordinary local file.</param>
    /// <param name="pixels">Physical icon size.</param>
    /// <returns>An owned icon or zero on a cache miss.</returns>
    internal static nint Read(string path, int pixels)
    {
        const int Release = 2;
        const int GetImage = 3;
        const uint CacheOnly = 0x10;
        const uint ThumbnailOnly = 0x08;
        const uint CropSquare = 0x20;
        using var apartment = new ShellApartment();
        _ = NativeMethods.SHCreateItemFromParsingName(path, 0, in FactoryId, out var factory);
        if (factory == 0)
        {
            return 0;
        }

        var table = *(nint**)factory;
        try
        {
            var get = (delegate* unmanaged[Stdcall]<nint, ImageSize, uint, nint*, int>)table[GetImage];
            nint bitmap = 0;
            var result = get(factory, new ImageSize { Width = pixels, Height = pixels }, CacheOnly | ThumbnailOnly | CropSquare, &bitmap);
            return TakeResult(result, bitmap);
        }
        finally
        {
            _ = ((delegate* unmanaged[Stdcall]<nint, uint>)table[Release])(factory);
        }
    }

    /// <summary>Consumes the shell result, including any bitmap returned on failure.</summary>
    /// <param name="result">Shell HRESULT.</param>
    /// <param name="bitmap">Owned image or zero.</param>
    /// <returns>Owned icon or zero.</returns>
    internal static nint TakeResult(int result, nint bitmap)
    {
        if (result < 0)
        {
            _ = NativeMethods.DeleteObject(bitmap);
            return 0;
        }

        return TakeBitmap(bitmap);
    }

    /// <summary>Copies the colour bitmap into an independently owned Windows icon.</summary>
    /// <param name="bitmap">Owned HBITMAP.</param>
    /// <returns>Owned icon or zero on conversion failure.</returns>
    internal static nint TakeBitmap(nint bitmap)
    {
        const int WordBits = 16;
        if (bitmap == 0)
        {
            return 0;
        }

        nint mask = 0;
        try
        {
            BitmapInfo info = default;
            _ = NativeMethods.GetObjectW(bitmap, sizeof(BitmapInfo), &info);
            if ((uint)(info.Width - 1) >= Maximum || (uint)(info.Height - 1) >= Maximum)
            {
                return 0;
            }

            // Monochrome scan lines are aligned to a WORD. Zero mask bits preserve opaque RGB.
            var words = ((info.Width + WordBits - 1) / WordBits) * info.Height;
            var bits = stackalloc ushort[Maximum * Maximum / WordBits];
            new Span<ushort>(bits, words).Clear();
            mask = NativeMethods.CreateBitmap(info.Width, info.Height, 1, 1, bits);
            var icon = new IconInfo { Icon = 1, X = 0, Y = 0, Mask = mask, Color = bitmap };
            return NativeMethods.CreateIconIndirect(&icon);
        }
        finally
        {
            _ = NativeMethods.DeleteObject(mask);
            _ = NativeMethods.DeleteObject(bitmap);
        }
    }

    /// <summary>Native SIZE passed by value.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private readonly struct ImageSize
    {
        /// <summary>Gets the requested width.</summary>
        internal int Width { get; init; }

        /// <summary>Gets the requested height.</summary>
        internal int Height { get; init; }
    }

    /// <summary>Native BITMAP dimensions with room for the full structure on Windows x64.</summary>
    [StructLayout(LayoutKind.Explicit, Size = 32)]
    private readonly struct BitmapInfo
    {
        /// <summary>Gets the pixel width after the bitmap type.</summary>
        [field: FieldOffset(sizeof(int))]
        internal int Width { get; }

        /// <summary>Gets the pixel height after the width.</summary>
        [field: FieldOffset(sizeof(int) + sizeof(int))]
        internal int Height { get; }
    }

    /// <summary>Native ICONINFO with a four-byte BOOL.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private readonly struct IconInfo
    {
        /// <summary>Gets the native Icon value.</summary>
        internal int Icon { get; init; }

        /// <summary>Gets the native X value.</summary>
        internal uint X { get; init; }

        /// <summary>Gets the native Y value.</summary>
        internal uint Y { get; init; }

        /// <summary>Gets the native Mask value.</summary>
        internal nint Mask { get; init; }

        /// <summary>Gets the native Color value.</summary>
        internal nint Color { get; init; }
    }

    /// <summary>Windows image and bitmap imports.</summary>
    private static partial class NativeMethods
    {
        /// <summary>Obtains an owned shell interface.</summary>
        /// <param name="path">Local media file.</param>
        /// <param name="context">Optional bind context.</param>
        /// <param name="iid">Requested interface.</param>
        /// <param name="factory">Owned result.</param>
        /// <returns>HRESULT.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
        internal static partial int SHCreateItemFromParsingName(string path, nint context, in Guid iid, out nint factory);

        /// <summary>Reads bitmap dimensions.</summary>
        /// <param name="bitmap">Image handle.</param>
        /// <param name="size">Buffer size.</param>
        /// <param name="info">Native BITMAP.</param>
        /// <returns>Bytes returned.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("gdi32.dll")]
        internal static partial int GetObjectW(nint bitmap, int size, BitmapInfo* info);

        /// <summary>Creates a monochrome icon mask.</summary>
        /// <param name="width">Width.</param>
        /// <param name="height">Height.</param>
        /// <param name="planes">Plane count.</param>
        /// <param name="depth">Bits per pixel.</param>
        /// <param name="bits">Initial data.</param>
        /// <returns>Owned bitmap.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("gdi32.dll")]
        internal static partial nint CreateBitmap(int width, int height, uint planes, uint depth, ushort* bits);

        /// <summary>Copies the supplied bitmaps.</summary>
        /// <param name="info">Native ICONINFO.</param>
        /// <returns>Owned icon.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("user32.dll")]
        internal static partial nint CreateIconIndirect(IconInfo* info);

        /// <summary>Releases a GDI bitmap.</summary>
        /// <param name="bitmap">Owned handle.</param>
        /// <returns>Nonzero on success.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("gdi32.dll")]
        internal static partial int DeleteObject(nint bitmap);
    }
}
