// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace VeyloraRx.Windows.Tests;

/// <summary>Exercises blank image creation with Windows' native bitmap loader.</summary>
public sealed partial class ExplorerBitmapTests
{
    /// <summary>Verifies the complete image, dimensions, pixel colour and progress.</summary>
    /// <param name="name">Input with or without a case-preserved extension.</param>
    /// <param name="expected">Actual destination name.</param>
    /// <returns>File and native decoder assertions.</returns>
    [Test]
    [Arguments("Sketch", "Sketch.bmp")]
    [Arguments("Canvas.BMP", "Canvas.BMP")]
    public async Task CreatesBitmap(string name, string expected)
    {
        const int Side = 256;
        const int Pixels = Side * Side * 3;
        const int Header = 54;
        const int Width = 18;
        const int Height = 22;
        const uint FromFile = 0x10;
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var meter = new TransferMeter(CancellationToken.None);
            ExplorerFiles.NewBitmap(root.FullName, name, meter);
            var files = root.GetFiles();
            await Assert.That(files.Length).IsEqualTo(1);
            await Assert.That(files[0].Name).IsEqualTo(expected);
            var data = await File.ReadAllBytesAsync(files[0].FullName);
            await Assert.That(data.Length).IsEqualTo(Header + Pixels);
            await Assert.That(BitConverter.ToInt32(data, Width)).IsEqualTo(Side);
            await Assert.That(BitConverter.ToInt32(data, Height)).IsEqualTo(Side);
            await Assert.That(data.AsSpan(Header).ContainsAnyExcept(byte.MaxValue)).IsFalse();
            await Assert.That(meter.Read().Bytes).IsEqualTo((long)Pixels);
            var bitmap = NativeMethods.LoadImageW(0, files[0].FullName, 0, 0, 0, FromFile);
            await Assert.That(NativeMethods.DeleteObject(bitmap)).IsNotEqualTo(0);
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Never replaces user files or adopts an existing partial file.</summary>
    /// <returns>Destination, cancellation and staging assertions.</returns>
    [Test]
    public async Task ProtectsExistingFiles()
    {
        const int OriginalCount = 2;
        const string Existing = "Keep.bmp";
        const string Partial = "Reserved.partial";
        const string Original = "Existing file";
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var existing = Path.Join(root.FullName, Existing);
            var staging = Path.Join(root.FullName, Partial);
            await File.WriteAllTextAsync(existing, Original);
            await File.WriteAllTextAsync(staging, Original);
            var meter = new TransferMeter(CancellationToken.None) { StagingName = Partial };
            void Create(string name) => ExplorerFiles.NewBitmap(root.FullName, name, meter);
            await Assert.That(() => Create(Existing)).Throws<IOException>();
            await Assert.That(() => Create("Blocked")).Throws<IOException>();
            await Assert.That(() => Create("../outside")).Throws<ArgumentException>();
            await Assert.That(() => ExplorerFiles.NewBitmap(root.FullName, "Stopped", new(new(true)))).Throws<OperationCanceledException>();
            await Assert.That(await File.ReadAllTextAsync(existing)).IsEqualTo(Original);
            await Assert.That(await File.ReadAllTextAsync(staging)).IsEqualTo(Original);
            await Assert.That(root.GetFiles().Length).IsEqualTo(OriginalCount);
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Windows bitmap decoding and resource release.</summary>
    private static partial class NativeMethods
    {
        /// <summary>Loads an image directly from a local fixture.</summary>
        /// <param name="instance">Module handle.</param>
        /// <param name="name">Absolute file path.</param>
        /// <param name="type">Image type.</param>
        /// <param name="width">Desired width.</param>
        /// <param name="height">Desired height.</param>
        /// <param name="flags">Image loading options.</param>
        /// <returns>Bitmap handle or zero.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
        internal static partial nint LoadImageW(nint instance, string name, uint type, int width, int height, uint flags);

        /// <summary>Releases the temporary bitmap handle.</summary>
        /// <param name="bitmap">Owned native image.</param>
        /// <returns>Nonzero when a valid handle was released.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("gdi32.dll")]
        internal static partial int DeleteObject(nint bitmap);
    }
}
