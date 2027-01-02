// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using VeyloraRx.Shelf;

namespace VeyloraRx.Shelf.Tests;

/// <summary>Exercises directory snapshots across the enumeration buffer boundaries.</summary>
public sealed class FolderBufferTests
{
    /// <summary>Checks empty, exact-capacity, truncated, and omitted-entry snapshots.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task SnapshotsRetainMetadataAcrossBufferGrowth()
    {
        const int InitialCapacity = 256;
        const int Limit = 257;
        const int Total = 520;
        const long FileSize = 5;
        const string Staging = "staging.tmp";
        using var folder = new TestDirectory();
        var empty = FolderSnapshot.Read(folder.Path, FolderOrder.Name, CancellationToken.None);
        await Assert.That(empty.Count).IsEqualTo(0);
        await Assert.That(empty.Truncated).IsFalse();

        AddFiles(folder.Path, 0, InitialCapacity);
        var exact = FolderSnapshot.Read(folder.Path, FolderOrder.Name, false, InitialCapacity, CancellationToken.None);
        await Assert.That(exact.Count).IsEqualTo(InitialCapacity);
        await Assert.That(exact.Truncated).IsFalse();
        await Assert.That(exact[0].Name).IsEqualTo("item-000.txt");
        await Assert.That(exact[InitialCapacity - 1].Name).IsEqualTo("item-255.txt");

        AddFiles(folder.Path, InitialCapacity, Total);
        await File.WriteAllTextAsync(Path.Combine(folder.Path, Staging), "temporary");
        var limited = FolderSnapshot.Read(folder.Path, FolderOrder.Name, false, Limit, CancellationToken.None);
        await Assert.That(limited.Count).IsEqualTo(Limit);
        await Assert.That(limited.Truncated).IsTrue();

        var full = FolderSnapshot.Read(folder.Path, FolderOrder.Name, false, Total, static name => name == Staging, CancellationToken.None);
        var repeated = FolderSnapshot.Read(folder.Path, FolderOrder.Name, false, Total, static name => name == Staging, CancellationToken.None);
        await Assert.That(full.Count).IsEqualTo(Total);
        await Assert.That(full.Truncated).IsFalse();
        await Assert.That(full[0].Name).IsEqualTo("item-000.txt");
        await Assert.That(full[Total - 1].Name).IsEqualTo("item-519.txt");
        await Assert.That(full[0].Size).IsEqualTo(FileSize);
        await Assert.That(full[0].Attributes).IsEqualTo(File.GetAttributes(Path.Combine(folder.Path, full[0].Name)));
        await Assert.That(repeated.Count).IsEqualTo(Total);
        await Assert.That(repeated[Total - 1]).IsEqualTo(full[Total - 1]);
        await Assert.That(exact.Count).IsEqualTo(InitialCapacity);
        await Assert.That(exact[0]).IsEqualTo(full[0]);
        var changed = full[0] with { Name = "Copy", IsDirectory = true, Size = 0, ModifiedTicks = 0 };
        await Assert.That(changed).IsEqualTo(new("Copy", true, 0, 0) { Attributes = full[0].Attributes });
        await Assert.That(full[0]).IsEqualTo(repeated[0]);
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(folder.Path, full[0].Name))).IsEqualTo("value");
    }

    /// <summary>Releases scratch storage after a predicate failure and permits a later complete read.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task FailedEnumerationCanBeRetried()
    {
        const int Total = 520;
        const int InterruptAt = 258;
        using var folder = new TestDirectory();
        AddFiles(folder.Path, 0, Total);
        var before = FolderSnapshot.Read(folder.Path, FolderOrder.Name, CancellationToken.None);
        var calls = 0;
        bool Interrupt(string name)
        {
            _ = name;
            calls++;
            return calls == InterruptAt ? throw new InvalidOperationException("fixture interruption") : false;
        }

        await Assert.That(() => FolderSnapshot.Read(folder.Path, FolderOrder.Name, false, Total, Interrupt, CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(calls).IsEqualTo(InterruptAt);
        var after = FolderSnapshot.Read(folder.Path, FolderOrder.Name, CancellationToken.None);
        await Assert.That(after.Count).IsEqualTo(Total);
        await Assert.That(after.Truncated).IsFalse();
        await Assert.That(after[0]).IsEqualTo(before[0]);
        await Assert.That(after[Total - 1]).IsEqualTo(before[Total - 1]);
    }

    /// <summary>Checks cancellation after multiple full pages and verifies a clean second enumeration.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CancellationAcrossMultiplePages()
    {
        const int Total = 2306;
        const int InterruptAt = 2305;
        using var folder = new TestDirectory();
        AddFiles(folder.Path, 0, Total);
        using var cancellation = new CancellationTokenSource();
        var inspected = 0;
        bool CancelAtBoundary(string name)
        {
            _ = name;
            inspected++;
            if (inspected == InterruptAt)
            {
                cancellation.Cancel();
            }

            return false;
        }

        await Assert.That(() => FolderSnapshot.Read(folder.Path, FolderOrder.Name, false, Total, CancelAtBoundary, cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(inspected).IsEqualTo(InterruptAt);
        var retry = FolderSnapshot.Read(folder.Path, FolderOrder.Name, false, Total, CancellationToken.None);
        await Assert.That(retry.Count).IsEqualTo(Total);
        await Assert.That(retry.Truncated).IsFalse();
        var names = new HashSet<string>(StringComparer.Ordinal);
        for (var row = 0; row < retry.Count; row++)
        {
            _ = names.Add(retry[row].Name);
        }

        await Assert.That(names.Count).IsEqualTo(Total);
        await Assert.That(names.Contains("item-2305.txt")).IsTrue();
    }

    /// <summary>Creates uniquely named files in a newly created test fixture.</summary>
    /// <param name="directory">Fixture directory.</param>
    /// <param name="start">First file number.</param>
    /// <param name="end">Exclusive end number.</param>
    private static void AddFiles(string directory, int start, int end)
    {
        for (var index = start; index < end; index++)
        {
            File.WriteAllText(Path.Combine(directory, $"item-{index:D3}.txt"), "value");
        }
    }

    /// <summary>Owns a temporary directory created only for the current test.</summary>
    private sealed class TestDirectory : IDisposable
    {
        /// <summary>Initializes a new instance of the <see cref="TestDirectory"/> class.</summary>
        public TestDirectory() => _ = Directory.CreateDirectory(Path);

        /// <summary>Gets the fixture path.</summary>
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N"));

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Dispose() => Directory.Delete(Path, true);
    }
}
