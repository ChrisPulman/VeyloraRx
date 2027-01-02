// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Threading.Channels;
using VeyloraRx.Windows;

namespace VeyloraRx.Tests;

/// <summary>Verifies the read-only shared drive detail projection.</summary>
public sealed class DriveStorageTests
{
    /// <summary>Fictitious drive for the injected reader.</summary>
    private const string Root = @"Q:\";

    /// <summary>Folder navigation action.</summary>
    private const string Browse = "browse";

    /// <summary>Large capacity used to detect truncation.</summary>
    private const long Capacity = 1L << 40;

    /// <summary>Free space beyond the 32-bit boundary.</summary>
    private const long Available = 8L << 30;

    /// <summary>Bound on worker dispatch time.</summary>
    private const int TimeoutSeconds = 5;

    /// <summary>Simulated native error.</summary>
    private const int NativeFailure = -3;

    /// <summary>Simulated access denial.</summary>
    private const int AccessDenied = -2;

    /// <summary>Checks both 64-bit fields and errors independent of the drive query.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task DriveStorageDecodesNativeValues()
    {
        var results = new FolderView("Search", new Tile("Report", "file", "report.txt"), new Tile(Root, Browse, Root));
        await Assert.That(results.Columns(0).Kind).IsEqualTo("File");
        await Assert.That(results.Columns(1).Kind).IsEqualTo("Location");
        var info = new byte[IntPtr.Size + sizeof(long) + sizeof(long)];
        BinaryPrimitives.WriteInt64LittleEndian(info.AsSpan(IntPtr.Size), Capacity);
        BinaryPrimitives.WriteInt64LittleEndian(info.AsSpan(^sizeof(long)), Available);
        await Assert.That(DriveSpace.Decode(1, Available, Capacity, 0, info)).IsEqualTo(new(Available, Capacity, Available, Capacity));
        await Assert.That(DriveSpace.Decode(0, Available, Capacity, 1, info)).IsEqualTo(default(DriveSpace));
        BinaryPrimitives.WriteInt64LittleEndian(info.AsSpan(^sizeof(long)), -1);
        await Assert.That(DriveSpace.Decode(1, Available, Capacity, 0, info).Items).IsNull();
        BinaryPrimitives.WriteInt64LittleEndian(info.AsSpan(IntPtr.Size), -1);
        await Assert.That(DriveSpace.Decode(1, Available, Capacity, 0, info).Recycled).IsNull();
        var root = Path.GetPathRoot(Environment.SystemDirectory)!;
        var actual = DriveSpace.Read(root);
        await Assert.That(actual.Total > 0).IsTrue();
        await Assert.That(actual.Free >= 0).IsTrue();
        await Assert.That(actual.Items.HasValue).IsEqualTo(actual.Recycled.HasValue);
    }

    /// <summary>Verifies display states for unavailable, empty, singular and plural results.</summary>
    /// <param name="items">Simulated item count or a negative value for an offline volume.</param>
    /// <param name="expected">Expected Recycle Bin summary.</param>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    [Arguments(NativeFailure, "Unavailable")]
    [Arguments(AccessDenied, "Unavailable")]
    [Arguments(-1, "Unavailable")]
    [Arguments(0, "Empty")]
    [Arguments(1, "1 item · 1 B")]
    [Arguments(2, "2 items · 2 B")]
    public async Task DriveStorageSummary(int items, string expected)
    {
        var inbox = Channel.CreateUnbounded<Action>();
        var ready = 0;
        var storage = new DriveStorage(
            _ => items switch
            {
                NativeFailure => throw new System.ComponentModel.Win32Exception(),
                AccessDenied => throw new UnauthorizedAccessException(),
                -1 => throw new IOException(),
                _ => new(Available, Capacity, items, items),
            },
            action => inbox.Writer.TryWrite(action),
            () => ready++);
        var view = new FolderView("Drives", new Tile("Account", Browse, "account"), new Tile(Root, Browse, Root)) { FirstDrive = 1 };
        await Assert.That(view.Row(1).Metadata).IsNull();
        view.Storage = storage;
        await Assert.That(view.Row(0).Metadata).IsNull();
        await Assert.That(view.Columns(0).Kind).IsEmpty();
        await Assert.That(view.Columns(1).Size).IsEqualTo("…");
        await Assert.That(view.Row(1).Metadata).IsEqualTo("Reading drive details…");
        var publish = await inbox.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds));
        publish();
        await Assert.That(ready).IsEqualTo(1);
        await Assert.That(view.Columns(1).Size).IsEqualTo(expected);
        await Assert.That(view.Row(1).Metadata).IsEqualTo(items < 0
            ? "— free of —   ·   Recycle Bin: Unavailable"
            : $"8 GiB free of 1 TiB   ·   Recycle Bin: {expected}");
    }

    /// <summary>Notification bursts invalidate once and never duplicate a pending worker.</summary>
    /// <returns>Assertions after the stale and fresh reads.</returns>
    [Test]
    public async Task CoalescesChangesUntilNextVisibleRead()
    {
        const int Burst = 1024;
        const int ExpectedReads = 2;
        const int ExpectedPaints = 4;
        var inbox = Channel.CreateUnbounded<Action>();
        var reads = 0;
        var paints = 0;
        var storage = new DriveStorage(
            _ => new(Available, Capacity, Interlocked.Increment(ref reads), 0),
            action => inbox.Writer.TryWrite(action),
            () => paints++);
        var pending = storage.Get(Root);
        var first = await inbox.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds));
        for (var i = 0; i < Burst; i++)
        {
            storage.Invalidate();
        }

        await Assert.That(paints).IsEqualTo(1);
        await Assert.That(storage.Get(Root)).IsEqualTo(pending);
        first();
        await Assert.That(storage.Get(Root)).IsEqualTo(pending);
        var second = await inbox.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds));
        second();
        await Assert.That(storage.Get(Root).Bin).IsEqualTo("2 items · 0 B");
        await Assert.That(reads).IsEqualTo(ExpectedReads);
        storage.Invalidate();
        await Assert.That(paints).IsEqualTo(ExpectedPaints);
    }

    /// <summary>Discarding a stale result must permit a new read without concurrent duplicate calls.</summary>
    /// <returns>Assertions after two dispatches.</returns>
    [Test]
    public async Task DriveStorageRefresh()
    {
        var inbox = Channel.CreateUnbounded<Action>();
        const int ExpectedReads = 2;
        var reads = 0;
        var storage = new DriveStorage(
            _ => new(Available, Capacity, Interlocked.Increment(ref reads), 0),
            action => inbox.Writer.TryWrite(action),
            static () => { });
        var pending = storage.Get(Root);
        var first = await inbox.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds));
        storage.Reset();
        await Assert.That(storage.Get(Root)).IsEqualTo(pending);
        first();
        await Assert.That(storage.Get(Root)).IsEqualTo(pending);
        var second = await inbox.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds));
        second();
        await Assert.That(storage.Get(Root).Bin).IsEqualTo("2 items · 0 B");
        await Assert.That(reads).IsEqualTo(ExpectedReads);
    }
}
