// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Tests;

/// <summary>Checks thumbnail identity across changes to file metadata.</summary>
public sealed class ThumbnailRefreshTests
{
    /// <summary>The physical size used for image previews.</summary>
    private const int Preview = 48;

    /// <summary>Bounds asynchronous worker checks.</summary>
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(10);

    /// <summary>Reuses unchanged metadata and reloads when timestamp or size changes.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task MetadataChangesRequestFreshIcons()
    {
        const string Path = @"C:\Pictures\sample.png";
        const int Iterations = 1024;
        const int Versions = 3;
        const long Modified = 100;
        const long Size = 42;
        var loads = 0;
        var releases = 0;
        using var ready = new SemaphoreSlim(0);
        using var icons = new ApplicationIcons(
            (_, _, _) =>
            {
                var handle = Interlocked.Increment(ref loads);
                return new(handle, _ =>
                {
                    _ = Interlocked.Increment(ref releases);
                    return true;
                });
            },
            () => _ = ready.Release());
        var original = (Modified, Size);
        var changedTime = (Modified + 1, Size);
        var changedSize = (Modified + 1, Size + 1);

        await Assert.That(icons.Get(null, Path, Preview, 0, original)).IsNull();
        await Assert.That(await ready.WaitAsync(Deadline)).IsTrue();
        var first = icons.Get(null, Path, Preview, 0, original);
        await Assert.That(first).IsNotNull();

        var last = first;
        var start = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < Iterations; i++)
        {
            last = icons.Get(null, Path, Preview, 0, original);
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - start;
        await Assert.That(ReferenceEquals(first, last)).IsTrue();
        await Assert.That(allocated).IsEqualTo(0L);
        await Assert.That(icons.Get(null, Path, Preview, 0, changedTime)).IsNull();
        await Assert.That(await ready.WaitAsync(Deadline)).IsTrue();
        var second = icons.Get(null, Path, Preview, 0, changedTime);
        await Assert.That(second).IsNotNull();
        await Assert.That(ReferenceEquals(first, second)).IsFalse();
        await Assert.That(icons.Get(null, Path, Preview, 0, changedSize)).IsNull();
        await Assert.That(await ready.WaitAsync(Deadline)).IsTrue();
        var third = icons.Get(null, Path, Preview, 0, changedSize);
        await Assert.That(third).IsNotNull();
        await Assert.That(ReferenceEquals(second, third)).IsFalse();
        await Assert.That(loads).IsEqualTo(Versions);
        icons.Clear();
        await Assert.That(releases).IsEqualTo(loads);
        await Assert.That(third!.IsClosed).IsTrue();
    }

    /// <summary>A late old request cannot replace the result for changed metadata.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task LateCompletionKeepsVersionsSeparate()
    {
        const int Versions = 2;
        const string Path = @"C:\Pictures\sample.png";
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var resume = new ManualResetEventSlim();
        using var ready = new SemaphoreSlim(0);
        var loads = 0;
        var releases = 0;
        using var icons = new ApplicationIcons(
            (_, _, _) =>
            {
                var handle = Interlocked.Increment(ref loads);
                if (handle == 1)
                {
                    _ = started.TrySetResult();
                    _ = resume.Wait(Deadline);
                }

                return new(handle, _ =>
                {
                    _ = Interlocked.Increment(ref releases);
                    return true;
                });
            },
            () => _ = ready.Release());
        var original = (Modified: 100L, Size: 42L);
        var changed = (Modified: 101L, Size: 42L);
        try
        {
            await Assert.That(icons.Get(null, Path, Preview, 0, original)).IsNull();
            await started.Task.WaitAsync(Deadline);
            await Assert.That(icons.Get(null, Path, Preview, 0, changed)).IsNull();
        }
        finally
        {
            resume.Set();
        }

        await Assert.That(await ready.WaitAsync(Deadline)).IsTrue();
        await Assert.That(await ready.WaitAsync(Deadline)).IsTrue();
        var latest = icons.Get(null, Path, Preview, 0, changed);
        await Assert.That(latest).IsNotNull();
        await Assert.That(icons.Get(null, Path, Preview, 0, changed)).IsEqualTo(latest);
        await Assert.That(loads).IsEqualTo(Versions);
        icons.Clear();
        await Assert.That(latest!.IsClosed).IsTrue();
        await Assert.That(releases).IsEqualTo(loads);
    }
}
