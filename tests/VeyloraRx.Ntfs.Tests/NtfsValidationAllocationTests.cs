// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Ntfs;

namespace VeyloraRx.Ntfs.Tests;

/// <summary>Measures repeated validation of a real encoded journal record.</summary>
public sealed class NtfsValidationAllocationTests
{
    /// <summary>Number of measured validations.</summary>
    private const int Iterations = 256;

    /// <summary>Checks a staged inventory against a retained file data change without allocating.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task ConfirmDataChangeUsesNoManagedAllocations()
    {
        const ulong Root = 5;
        const ulong File = 12;
        const string Name = "sample.txt";
        const uint Overwrite = 1;
        var source = new NtfsTableSource();
        source.Files.Add(NtfsTableSource.Record(File, Root, Name));
        var index = new NtfsIndex(source.Feed, Root);
        var token = CancellationToken.None;
        var start = index.Refresh(token);
        source.Changes.Add(NtfsTableSource.Record(File, Root, Name, source.End, Overwrite));
        source.End++;
        var expected = (source.Id, source.End);
        var reads = 0;
        source.AfterBlock = () => reads++;
        var matching = index.Confirm(start, token) == expected;
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var iteration = 0; iteration < Iterations; iteration++)
        {
            matching &= index.Confirm(start, token) == expected;
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        await Assert.That(matching).IsTrue();
        await Assert.That(reads).IsEqualTo(Iterations + 1);
        await Assert.That(allocated).IsEqualTo(0L);
    }

    /// <summary>Checks unprivileged data-change validation without allocating.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task DataChangePreviewUsesNoManagedAllocations()
    {
        const ulong Root = 5;
        const ulong File = 12;
        const uint Overwrite = 1;
        var source = new NtfsTableSource();
        var feed = source.Feed;
        var token = CancellationToken.None;
        var start = feed.Checkpoint(token);
        source.Changes.Add(NtfsTableSource.Record(File, Root, "sample.txt", source.End, Overwrite));
        source.End++;
        var reads = 0;
        source.AfterBlock = () => reads++;
        var matching = feed.HasOnlyDataChanges(start, source.End, token);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var iteration = 0; iteration < Iterations; iteration++)
        {
            matching &= feed.HasOnlyDataChanges(start, source.End, token);
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        await Assert.That(matching).IsTrue();
        await Assert.That(reads).IsEqualTo(Iterations + 1);
        await Assert.That(allocated).IsEqualTo(0L);
    }
}
