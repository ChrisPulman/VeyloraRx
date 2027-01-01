// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;
using TUnit.Assertions;
using TUnit.Core;

namespace VeyloraRx.Clipboard.Tests;

/// <summary>Checks native drop memory without opening the user's clipboard.</summary>
public sealed partial class FileClipboardTests
{
    /// <summary>Checks ownership transfer and releases only the rejected allocation.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task OfferOwnership()
    {
        using var native = new FakeClipboardNative { Heap = new() };
        ClipboardText.Context.Value = new(native);
        try
        {
            await Assert.That(static () => ClipboardText.OfferFiles(1, [@"C:\one"], null!)).Throws<ArgumentNullException>();
            await Assert.That(ClipboardText.OfferFiles(1, [@"C:\one"], static (_, _) => false)).IsFalse();
            await Assert.That(native.Frees).IsEqualTo(1);
            nint received = 0;
            await Assert.That(ClipboardText.OfferFiles(1, [@"C:\two"], (_, memory) =>
            {
                received = memory;
                return true;
            })).IsTrue();
            var paths = ClipboardText.ReadDrop(received);
            await Assert.That(paths.Length).IsEqualTo(1);
            await Assert.That(paths[0]).IsEqualTo(@"C:\two");
            await Assert.That(native.Frees).IsEqualTo(1);
            await Assert.That(native.LastFormat).IsZero();
        }
        finally
        {
            ClipboardText.Context.Value = null;
        }
    }

    /// <summary>Confirms Windows can enumerate Unicode paths from the exact movable handle.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task WindowsReadsSelection()
    {
        const uint Format = 15;
        const int Header = 20;
        const int Wide = 16;
        const int Terminators = 4;
        string[] paths = [@"C:\Sample folder\α🙂.txt", @"\\server\share\Other folder"];
        using var native = new FakeClipboardNative { Heap = new() };
        ClipboardText.Context.Value = new(native);
        try
        {
            await Assert.That(ClipboardText.WriteFiles(1, paths)).IsTrue();
        }
        finally
        {
            ClipboardText.Context.Value = null;
        }

        await Assert.That(native.LastFormat).IsEqualTo(Format);
        await Assert.That(native.Frees).IsEqualTo(0);
        var pointer = native.GlobalLock(native.Data);
        try
        {
            await Assert.That(Marshal.ReadInt32(pointer)).IsEqualTo(Header);
            await Assert.That(Marshal.ReadInt32(pointer, Wide)).IsEqualTo(1);
            await Assert.That(Marshal.ReadInt32(pointer, (int)native.Size - Terminators)).IsEqualTo(0);
        }
        finally
        {
            _ = native.GlobalUnlock(native.Data);
        }

        await Assert.That(NativeMethods.Query(native.Data, uint.MaxValue, 0, 0)).IsEqualTo((uint)paths.Length);
        for (var i = 0; i < paths.Length; i++)
        {
            await Assert.That(ReadPath(native.Data, (uint)i)).IsEqualTo(paths[i]);
        }
    }

    /// <summary>Checks read ownership, contention and the block limit without opening the desktop clipboard.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ImportSelection()
    {
        const int TooLarge = 1_048_577;
        const int Closed = 4;
        const int Unlocked = 4;
        string[] paths = [@"C:\Folder\α🙂.txt", @"\\server\share\Another file"];
        using var native = new FakeClipboardNative { Heap = new() };
        ClipboardText.Context.Value = new(native);
        try
        {
            await Assert.That(ClipboardText.WriteFiles(1, paths)).IsTrue();
            await Assert.That(ClipboardText.ReadFiles(1).AsSpan().SequenceEqual(paths)).IsTrue();
            await Assert.That(ClipboardText.ReadDrop(native.Data).AsSpan().SequenceEqual(paths)).IsTrue();
            native.Failure = "open";
            await Assert.That(ClipboardText.ReadFiles(1)).IsEmpty();
            native.Failure = "lock";
            await Assert.That(ClipboardText.ReadFiles(1)).IsEmpty();
            native.Failure = string.Empty;
            native.Size = TooLarge;
            await Assert.That(ClipboardText.ReadFiles(1)).IsEmpty();
            await Assert.That(native.Closes).IsEqualTo(Closed);
            await Assert.That(native.Unlocks).IsEqualTo(Unlocked);
            await Assert.That(native.Frees).IsEqualTo(0);
        }
        finally
        {
            ClipboardText.Context.Value = null;
        }
    }

    /// <summary>Checks legacy lists reject the entire batch if one path or its framing is invalid.</summary>
    /// <returns>Assertions on owned buffers.</returns>
    [Test]
    public async Task ParseDrop_InvalidBatch_NoPartialPaths()
    {
        const int Header = 20;
        const int TooLarge = 1_048_577;
        const int TooMany = 1025;
        await Assert.That(ClipboardAccessor.ParseDrop(new byte[Header])).IsEmpty();
        await Assert.That(ClipboardAccessor.ParseDrop(new byte[TooLarge])).IsEmpty();
        var block = new byte[Header + 1];
        await Assert.That(ClipboardAccessor.ParseDrop(block)).IsEmpty();
        BinaryPrimitives.WriteInt32LittleEndian(block, block.Length);
        await Assert.That(ClipboardAccessor.ParseDrop(block)).IsEmpty();
        await Assert.That(Parse("C:\\valid\0relative\0\0")).IsEmpty();
        await Assert.That(Parse("C:\\valid\0D:\\\0\0")).IsEmpty();
        await Assert.That(Parse("C:\\valid\0")).IsEmpty();
        await Assert.That(Parse(string.Concat(Enumerable.Repeat("C:\\a\0", TooMany)) + '\0')).IsEmpty();
        await Assert.That(Parse("C:\\valid\0\0")[0]).IsEqualTo(@"C:\valid");

        static string[] Parse(string names)
        {
            var bytes = new byte[Header + names.Length];
            BinaryPrimitives.WriteInt32LittleEndian(bytes, Header);
            _ = Encoding.ASCII.GetBytes(names, bytes.AsSpan(Header));
            return ClipboardAccessor.ParseDrop(bytes);
        }
    }

    /// <summary>Rejects partial and oversized lists before requesting clipboard ownership.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ValidatesEntireSelection()
    {
        const int Excess = 1_025;
        const int Capacity = 524_288;
        const string FileName = @"C:\file";
        using var native = new FakeClipboardNative();
        var accessor = new ClipboardAccessor(native);
        await Assert.That(accessor.WriteFiles(0, [FileName])).IsFalse();
        await Assert.That(accessor.WriteFiles(1, [])).IsFalse();
        await Assert.That(accessor.WriteFiles(1, new string[Excess])).IsFalse();
        await Assert.That(accessor.WriteFiles(1, [FileName, null!])).IsFalse();
        await Assert.That(accessor.WriteFiles(1, [FileName, new string('a', Capacity)])).IsFalse();
        await Assert.That(accessor.WriteFiles(1, [FileName, "relative"])).IsFalse();
        await Assert.That(accessor.WriteFiles(1, [FileName, "C:\\one\0two"])).IsFalse();
        await Assert.That(native.Size).IsEqualTo((nuint)0);
        native.Failure = "set";
        await Assert.That(accessor.WriteFiles(1, [FileName])).IsFalse();
        await Assert.That(native.Closes).IsEqualTo(1);
        await Assert.That(native.Frees).IsEqualTo(1);
    }

    /// <summary>Reads one path from a private global handle.</summary>
    /// <param name="memory">File list.</param>
    /// <param name="index">Entry ordinal.</param>
    /// <returns>Path returned by Windows.</returns>
    private static unsafe string ReadPath(nint memory, uint index)
    {
        const int Capacity = 256;
        char* buffer = stackalloc char[Capacity];
        var length = NativeMethods.Query(memory, index, (nint)buffer, Capacity);
        return new(buffer, 0, (int)length);
    }

    /// <summary>Native shell parser for isolated clipboard data.</summary>
    private static partial class NativeMethods
    {
        /// <summary>Queries a file name or the total number of entries.</summary>
        /// <param name="memory">File list.</param>
        /// <param name="index">File ordinal or the count sentinel.</param>
        /// <param name="buffer">Optional name destination.</param>
        /// <param name="capacity">Destination character capacity.</param>
        /// <returns>File count or characters copied.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("shell32.dll", EntryPoint = "DragQueryFileW")]
        internal static partial uint Query(nint memory, uint index, nint buffer, uint capacity);
    }
}
