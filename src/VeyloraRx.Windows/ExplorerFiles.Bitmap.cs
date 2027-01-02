// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;

namespace VeyloraRx.Windows;

/// <summary>Creates a blank colour image on the transfer worker.</summary>
public static partial class ExplorerFiles
{
    /// <summary>Logical width and height, giving DWORD-aligned scanlines.</summary>
    private const int Side = 256;

    /// <summary>Number of bytes per BGR pixel.</summary>
    private const int BytesPerPixel = 3;

    /// <summary>File and information headers combined.</summary>
    private const int HeaderSize = 54;

    /// <summary>Writes a complete image beside the destination and publishes without replacement.</summary>
    /// <param name="directory">Existing destination directory.</param>
    /// <param name="name">Leaf name with an optional BMP extension.</param>
    /// <param name="meter">Operation progress and cancellation.</param>
    /// <exception cref="IOException">The requested name is already occupied or writing fails.</exception>
    internal static void NewBitmap(string directory, string name, TransferMeter meter)
    {
        const string Extension = ".bmp";
        meter.Token.ThrowIfCancellationRequested();
        ValidateName(name);
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        CheckEntry(File.GetAttributes(root), root);
        var leaf = name.EndsWith(Extension, StringComparison.OrdinalIgnoreCase) ? name : name + Extension;
        var target = Path.Join(root, leaf);
        if (Path.Exists(target))
        {
            throw new IOException("An item already has this bitmap name.");
        }

        var staging = Path.Join(root, meter.StagingName ?? NewStagingName());
        WriteBitmap(staging, meter);
        PublishCopy(staging, target, meter.Token);
    }

    /// <summary>Streams three equal pixel blocks from one pooled buffer. Each scanline is DWORD aligned.</summary>
    /// <param name="staging">Exclusive sibling file.</param>
    /// <param name="meter">Worker progress and cancellation.</param>
    private static void WriteBitmap(string staging, TransferMeter meter)
    {
        const int Block = Side * Side;
        using var handle = File.OpenHandle(staging, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        Span<byte> header = stackalloc byte[HeaderSize];
        WriteHeader(header);
        RandomAccess.Write(handle, header, 0);
        var pixels = ArrayPool<byte>.Shared.Rent(Block);
        try
        {
            var white = pixels.AsSpan(0, Block);
            white.Fill(byte.MaxValue);
            for (var offset = 0; offset < Block * BytesPerPixel; offset += Block)
            {
                meter.Token.ThrowIfCancellationRequested();
                RandomAccess.Write(handle, white, HeaderSize + offset);
                meter.Advance(Block);
            }

            RandomAccess.FlushToDisk(handle);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(pixels);
        }
    }

    /// <summary>Encodes a BMP file header and an uncompressed BITMAPINFOHEADER.</summary>
    /// <param name="header">Combined header buffer.</param>
    private static void WriteHeader(Span<byte> header)
    {
        const int FileSize = 2;
        const int PixelOffset = 10;
        const int Info = 14;
        const int Width = 18;
        const int Height = 22;
        const int Planes = 26;
        const int Depth = 28;
        const int ImageSize = 34;
        const int PixelBytes = Side * Side * BytesPerPixel;
        const int BitsPerByte = 8;
        header.Clear();
        "BM"u8.CopyTo(header);
        BinaryPrimitives.WriteInt32LittleEndian(header[FileSize..], HeaderSize + PixelBytes);
        BinaryPrimitives.WriteInt32LittleEndian(header[PixelOffset..], HeaderSize);
        BinaryPrimitives.WriteInt32LittleEndian(header[Info..], HeaderSize - Info);
        BinaryPrimitives.WriteInt32LittleEndian(header[Width..], Side);
        BinaryPrimitives.WriteInt32LittleEndian(header[Height..], Side);
        BinaryPrimitives.WriteInt16LittleEndian(header[Planes..], 1);
        BinaryPrimitives.WriteInt16LittleEndian(header[Depth..], BytesPerPixel * BitsPerByte);
        BinaryPrimitives.WriteInt32LittleEndian(header[ImageSize..], PixelBytes);
    }
}
