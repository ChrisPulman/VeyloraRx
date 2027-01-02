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

    /// <summary>Shares one Windows association per pixel size across two folders and mixed suffix casing.</summary>
    /// <param name="extension">Canonical file type.</param>
    /// <param name="remote">Whether each file requires recall.</param>
    /// <returns>Demand, ownership and allocation assertions.</returns>
    [Test]
    [Arguments(".txt", false)]
    [Arguments(".mp3", true)]
    [Arguments(".docx", true)]
    public async Task OrdinaryFileScanSharesTypeIcons(string extension, bool remote)
    {
        const int Count = 1024;
        const int Small = 24;
        const int Sizes = 2;
        var upper = extension.ToUpperInvariant();
        var rows = new Tile[Count];
        for (var index = 0; index < rows.Length; index++)
        {
            var path = index % Sizes == 0 ? $@"C:\Notes\{index}{extension}" : $@"D:\Archive\{index}{upper}";
            rows[index] = new(path, "file", path) { Remote = remote };
        }

        var loads = 0;
        var releases = 0;
        using var ready = new SemaphoreSlim(0);
        using var icons = new ApplicationIcons(
            (_, _, pixels) =>
            {
                _ = Interlocked.Increment(ref loads);
                return new(pixels, _ =>
                {
                    _ = Interlocked.Increment(ref releases);
                    return true;
                });
            },
            () => _ = ready.Release());

        foreach (var pixels in new[] { Small, Pixels })
        {
            var key = Desktop.FileIconKey(rows[0], pixels, true)!;
            await Assert.That(key).IsEqualTo(extension);
            _ = icons.Get(null, key, pixels, 0);
            await Assert.That(await ready.WaitAsync(Deadline)).IsTrue();
            var expected = icons.Peek(null, key, pixels);
            await Assert.That(expected).IsNotNull();
            var same = true;
            var before = GC.GetAllocatedBytesForCurrentThread();
            foreach (ref readonly var row in rows.AsSpan())
            {
                var target = Desktop.FileIconKey(row, pixels, true)!;
                same &= ReferenceEquals(icons.Get(null, target, pixels, 0), expected);
                same &= ReferenceEquals(icons.Peek(null, target, pixels), expected);
            }

            var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            await Assert.That(bytes).IsEqualTo(0L);
            await Assert.That(same).IsTrue();
        }

        await Assert.That(loads).IsEqualTo(Sizes);
        await Assert.That(icons.AtCapacity).IsFalse();
        icons.Clear();
        await Assert.That(releases).IsEqualTo(Sizes);
    }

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
        await CheckReleases(releaseCounts, loads, releases);
    }

    /// <summary>Measures demand scans with and without a second window revisiting a small working set.</summary>
    /// <param name="count">Number of distinct scrolling targets.</param>
    /// <param name="hot">Number of frequently drawn icons interleaved with scrolling.</param>
    /// <returns>Warm hits and ownership assertions.</returns>
    [Test]
    [Arguments(320, 0)]
    [Arguments(320, 8)]
    [Arguments(512, 0)]
    [Arguments(512, 8)]
    [Arguments(1024, 0)]
    [Arguments(1024, 8)]
    [Arguments(4096, 0)]
    [Arguments(4096, 8)]
    [Arguments(8192, 0)]
    [Arguments(8192, 8)]
    public async Task LongIconScans(int count, int hot)
    {
        const int Passes = 5;
        var paths = ScanPaths(count + hot);
        var releases = new int[paths.Length * Passes];
        var loaded = 0;
        var released = 0;
        using var ready = new SemaphoreSlim(0);
        using var icons = new ApplicationIcons(
            (_, _, _) =>
            {
                var id = Interlocked.Increment(ref loaded);
                return new(id, _ =>
                {
                    _ = Interlocked.Increment(ref releases[id - 1]);
                    _ = Interlocked.Increment(ref released);
                    return true;
                });
            },
            () => _ = ready.Release());
        var hits = new int[Passes];
        for (var pass = 0; pass < Passes; pass++)
        {
            for (var index = 0; index < count; index++)
            {
                if (hot > 0)
                {
                    await CheckPeer(icons, paths[count + (index % hot)], pass == 0 && index < hot, ready);
                }

                var icon = icons.Get(null, paths[index], Pixels, 0);
                if (icon is null)
                {
                    await Assert.That(await ready.WaitAsync(Deadline)).IsTrue();
                }
                else
                {
                    hits[pass]++;
                    await Assert.That(icon.IsClosed).IsFalse();
                }

                await Assert.That(Volatile.Read(ref loaded) - Volatile.Read(ref released)).IsLessThanOrEqualTo(Capacity);
            }
        }

        await ReportScan(count, hot, hits);
        icons.Clear();
        await CheckReleases(releases, loaded, released);
    }

    /// <summary>Reopening a browser reuses scrubbed cache nodes while another native lookup is stalled.</summary>
    /// <returns>Allocation, ownership and publication checks.</returns>
    [Test]
    public async Task ReopenWithoutAllocatingNodes()
    {
        const int Cycles = 16;
        var paths = ScanPaths(Capacity);
        using var resume = new ManualResetEventSlim();
        using var ready = new SemaphoreSlim(0);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var icons = new ApplicationIcons(
            (_, path, _) =>
            {
                if (path == paths[0])
                {
                    started.SetResult();
                    _ = resume.Wait(Deadline);
                }

                return new(1, handle =>
                {
                    _ = closed.TrySetResult();
                    return handle == 1;
                });
            },
            () => _ = ready.Release());

        _ = icons.Get(null, paths[1], Pixels, 0, fileOnly: true);
        await Assert.That(await ready.WaitAsync(Deadline)).IsTrue();
        _ = icons.Get(null, paths[0], Pixels, 0);
        await started.Task.WaitAsync(Deadline);
        QueueBrowserRows(icons, paths);
        icons.ReleaseFileIcons();
        await Assert.That(closed.Task.IsCompletedSuccessfully).IsTrue();
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var cycle = 0; cycle < Cycles; cycle++)
        {
            QueueBrowserRows(icons, paths);
            icons.ReleaseFileIcons();
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        _ = icons.Get(null, paths[1], Pixels, 0);
        icons.ReleaseFileIcons();
        resume.Set();
        await Assert.That(await ready.WaitAsync(Deadline)).IsTrue();
        await Assert.That(await ready.WaitAsync(Deadline)).IsTrue();
        await Assert.That(allocated).IsEqualTo(0L);
        await Assert.That(icons.Peek(null, paths[1], Pixels)).IsNotNull();
        await Assert.That(icons.Peek(null, paths[^1], Pixels)).IsNull();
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

    /// <summary>Preserves pass counts in the hosted job log.</summary>
    /// <param name="count">Number of scanning paths.</param>
    /// <param name="hot">Number of recurring peer keys.</param>
    /// <param name="hits">Scrolling hits per pass.</param>
    /// <returns>Completion of report output.</returns>
    private static async Task ReportScan(int count, int hot, int[] hits)
    {
        await Assert.That(hits[0]).IsEqualTo(0);
        const int MinimumHits = 96;
        for (var pass = 1; pass < hits.Length; pass++)
        {
            await Assert.That(hits[pass]).IsGreaterThanOrEqualTo(MinimumHits);
        }

        var summary = $"scan={count} peer={hot} hits={string.Join(',', hits)}";
        await TestContext.Current!.OutputWriter.WriteLineAsync(summary);
        if (Environment.GetEnvironmentVariable("VEYLORARX_SCROLL_REPORT") is not { Length: > 0 } directory)
        {
            return;
        }

        var path = Path.Join(directory, $"scan-{count}-{hot}.txt");
        await using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        await using var writer = new StreamWriter(stream);
        await writer.WriteLineAsync(summary);
    }

    /// <summary>Queues the full remaining cache behind the first blocking lookup.</summary>
    /// <param name="icons">Shared cache.</param>
    /// <param name="paths">Prepared path strings.</param>
    private static void QueueBrowserRows(ApplicationIcons icons, string[] paths)
    {
        for (var index = 1; index < paths.Length; index++)
        {
            _ = icons.Get(null, paths[index], Pixels, 0, fileOnly: true);
        }
    }

    /// <summary>Checks ownership after the final clear.</summary>
    /// <param name="counts">Release counts by fake native handle.</param>
    /// <param name="loaded">Total loads.</param>
    /// <param name="released">Total release callbacks.</param>
    /// <returns>The asynchronous assertions.</returns>
    private static async Task CheckReleases(int[] counts, int loaded, int released)
    {
        await Assert.That(loaded).IsEqualTo(released);
        for (var i = 0; i < loaded; i++)
        {
            await Assert.That(counts[i]).IsEqualTo(1);
        }
    }

    /// <summary>Builds unique paths before scanning.</summary>
    /// <param name="count">Number of paths including the peer window.</param>
    /// <returns>Prepared demand keys.</returns>
    private static string[] ScanPaths(int count)
    {
        var paths = new string[count];
        for (var index = 0; index < paths.Length; index++)
        {
            paths[index] = $@"C:\Pictures\long-{index}.png";
        }

        return paths;
    }

    /// <summary>Verifies that scanning never displaces the active window's working set.</summary>
    /// <param name="icons">Shared cache.</param>
    /// <param name="path">A frequently requested target.</param>
    /// <param name="cold">First request for this target.</param>
    /// <param name="ready">Worker signal.</param>
    /// <returns>Availability assertions.</returns>
    private static async Task CheckPeer(ApplicationIcons icons, string path, bool cold, SemaphoreSlim ready)
    {
        var peer = icons.Get(null, path, Pixels, 0);
        if (cold)
        {
            await Assert.That(await ready.WaitAsync(Deadline)).IsTrue();
        }
        else
        {
            await Assert.That(peer is { IsClosed: false }).IsTrue();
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
