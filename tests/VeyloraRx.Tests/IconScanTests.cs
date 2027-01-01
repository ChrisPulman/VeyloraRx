// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Tests;

/// <summary>Checks repeated demand scans just beyond the icon cache capacity.</summary>
public sealed class IconScanTests
{
    /// <summary>The maximum number of retained icons.</summary>
    private const int Capacity = 128;

    /// <summary>The physical size used for image previews.</summary>
    private const int Pixels = 48;

    /// <summary>Bounds asynchronous worker checks.</summary>
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(10);

    /// <summary>Repeated demand scans retain most icons while bounding and releasing handles.</summary>
    /// <param name="count">Number of distinct targets in one scan.</param>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    [Arguments(129)]
    [Arguments(144)]
    public async Task RepeatedDemandScanRetainsMostIcons(int count)
    {
        const int WarmPasses = 4;
        const int Quarters = 4;
        const int MinimumHits = 3;
        var paths = new string[count];
        for (var i = 0; i < paths.Length; i++)
        {
            paths[i] = $@"C:\Pictures\scan-{i}.png";
        }

        var loads = 0;
        var releases = 0;
        var releaseCounts = new int[count * (WarmPasses + 1)];
        using var ready = new SemaphoreSlim(0);
        using var icons = new ApplicationIcons(
            (_, _, _) =>
            {
                var id = Interlocked.Increment(ref loads);
                return new(id, _ =>
                {
                    _ = Interlocked.Increment(ref releaseCounts[id - 1]);
                    _ = Interlocked.Increment(ref releases);
                    return true;
                });
            },
            () => _ = ready.Release());

        var hits = 0;
        for (var pass = 0; pass <= WarmPasses; pass++)
        {
            foreach (var path in paths)
            {
                var icon = icons.Get(null, path, Pixels, 0);
                if (icon is null)
                {
                    await Assert.That(await ready.WaitAsync(Deadline)).IsTrue();
                }
                else
                {
                    await Assert.That(icon.IsClosed).IsFalse();
                    if (pass > 0)
                    {
                        hits++;
                    }
                }

                await Assert.That(Volatile.Read(ref loads) - Volatile.Read(ref releases)).IsLessThanOrEqualTo(Capacity);
            }
        }

        await Assert.That(hits * Quarters).IsGreaterThanOrEqualTo(count * WarmPasses * MinimumHits);
        icons.Clear();
        await Assert.That(releases).IsEqualTo(loads);
        for (var i = 0; i < loads; i++)
        {
            await Assert.That(releaseCounts[i]).IsEqualTo(1);
        }
    }

    /// <summary>A stalled worker cannot publish into a recycled request or displace the latest visible targets.</summary>
    /// <returns>Worker order and allocation assertions.</returns>
    [Test]
    public async Task StalledScansReusePendingNodes()
    {
        const int Samples = 8;
        var paths = new string[Capacity + 1];
        for (var index = 0; index < paths.Length; index++)
        {
            paths[index] = $"photo-{index}.png";
        }

        using var resume = new ManualResetEventSlim();
        using var ready = new SemaphoreSlim(0);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stale = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var order = new List<string>(Capacity);
        using var icons = new ApplicationIcons(
            (_, path, _) =>
            {
                if (started.TrySetResult())
                {
                    _ = resume.Wait(Deadline);
                    return new(1, _ => stale.TrySetResult());
                }

                order.Add(path);
                return new(1, static _ => true);
            },
            () => _ = ready.Release());

        _ = icons.Get(null, paths[0], Pixels, 0);
        await started.Task.WaitAsync(Deadline);
        Scan(icons, paths);
        Scan(icons, paths);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var pass = 0; pass < Samples; pass++)
        {
            Scan(icons, paths);
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        resume.Set();
        await stale.Task.WaitAsync(Deadline);
        for (var index = 0; index < Capacity; index++)
        {
            await Assert.That(await ready.WaitAsync(Deadline)).IsTrue();
        }

        await Assert.That(allocated).IsEqualTo(0L);
        await Assert.That(order.Count).IsEqualTo(Capacity);
        for (var index = 0; index < Capacity; index++)
        {
            await Assert.That(order[index]).IsEqualTo(paths[Capacity - index]);
        }
    }

    /// <summary>Requests each target in visible order.</summary>
    /// <param name="icons">Shared icon cache.</param>
    /// <param name="paths">Prebuilt target names.</param>
    private static void Scan(ApplicationIcons icons, string[] paths)
    {
        foreach (var path in paths)
        {
            _ = icons.Get(null, path, Pixels, 0);
        }
    }
}
