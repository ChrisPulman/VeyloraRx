// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Tests;

/// <summary>Checks cache-only painting under icon cache pressure.</summary>
public sealed class IconPressureTests
{
    /// <summary>The maximum number of retained entries.</summary>
    private const int Capacity = 128;

    /// <summary>The physical size used for image previews.</summary>
    private const int Pixels = 48;

    /// <summary>Bounds asynchronous worker checks.</summary>
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(10);

    /// <summary>Painting more items than the cache holds neither schedules work nor changes eviction order.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task StableRepaintDoesNotChurnOrPromoteEntries()
    {
        const int Passes = 16;
        const int Evictions = 2;
        var paths = new string[Capacity + 1];
        for (var i = 0; i < paths.Length; i++)
        {
            paths[i] = $@"C:\Pictures\{i}.png";
        }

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

        for (var i = 0; i < paths.Length; i++)
        {
            await Assert.That(icons.Get(null, paths[i], Pixels, 0)).IsNull();
            await Assert.That(await ready.WaitAsync(Deadline)).IsTrue();
        }

        var oldest = icons.Peek(null, paths[1], Pixels);
        await Assert.That(oldest).IsNotNull();
        await Assert.That(icons.Peek(null, paths[0], Pixels)).IsNull();
        await Assert.That(loads).IsEqualTo(Capacity + 1);
        await Assert.That(releases).IsEqualTo(1);

        var start = GC.GetAllocatedBytesForCurrentThread();
        for (var pass = 0; pass < Passes; pass++)
        {
            for (var i = 0; i < paths.Length; i++)
            {
                _ = icons.Peek(null, paths[i], Pixels);
            }
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - start;
        await Assert.That(allocated).IsEqualTo(0L);
        await Assert.That(loads).IsEqualTo(Capacity + 1);
        await Assert.That(releases).IsEqualTo(1);
        await Assert.That(ReferenceEquals(oldest, icons.Peek(null, paths[1], Pixels))).IsTrue();

        await Assert.That(icons.Get(null, paths[0], Pixels, 0)).IsNull();
        await Assert.That(await ready.WaitAsync(Deadline)).IsTrue();
        await Assert.That(oldest!.IsClosed).IsTrue();
        await Assert.That(icons.Peek(null, paths[1], Pixels)).IsNull();
        await Assert.That(icons.Peek(null, paths[0], Pixels)).IsNotNull();
        await Assert.That(loads).IsEqualTo(Capacity + Evictions);
        await Assert.That(releases).IsEqualTo(Evictions);
        icons.Clear();
        await Assert.That(releases).IsEqualTo(loads);
    }

    /// <summary>Peeks distinguish thumbnail versions and observe explicit refresh without initiating loads.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task PeekRespectsVersionsAndRefresh()
    {
        const int Versions = 2;
        const int Reloaded = 3;
        const string Path = @"C:\Pictures\photo.png";
        var original = (Modified: 100L, Size: 42L);
        var changed = (Modified: 101L, Size: 42L);
        var loads = 0;
        using var ready = new SemaphoreSlim(0);
        using var icons = new ApplicationIcons(
            (_, _, _) => new(Interlocked.Increment(ref loads), static _ => true),
            () => _ = ready.Release());

        await Assert.That(icons.Peek(null, Path, Pixels, original)).IsNull();
        await Assert.That(loads).IsEqualTo(0);
        await Assert.That(icons.Get(null, Path, Pixels, 0, original)).IsNull();
        await Assert.That(await ready.WaitAsync(Deadline)).IsTrue();
        var first = icons.Peek(null, Path, Pixels, original);
        await Assert.That(first).IsNotNull();
        await Assert.That(icons.Peek(null, Path, Pixels, changed)).IsNull();
        await Assert.That(loads).IsEqualTo(1);

        await Assert.That(icons.Get(null, Path, Pixels, 0, changed)).IsNull();
        await Assert.That(await ready.WaitAsync(Deadline)).IsTrue();
        var second = icons.Peek(null, Path, Pixels, changed);
        await Assert.That(second).IsNotNull();
        await Assert.That(ReferenceEquals(first, second)).IsFalse();
        icons.RefreshImages(@"C:\Pictures");
        await Assert.That(first!.IsClosed).IsTrue();
        await Assert.That(second!.IsClosed).IsTrue();
        await Assert.That(icons.Peek(null, Path, Pixels, original)).IsNull();
        await Assert.That(icons.Peek(null, Path, Pixels, changed)).IsNull();
        await Assert.That(loads).IsEqualTo(Versions);
        await Assert.That(icons.Get(null, Path, Pixels, 0, changed)).IsNull();
        await Assert.That(await ready.WaitAsync(Deadline)).IsTrue();
        await Assert.That(icons.Peek(null, Path, Pixels, changed)).IsNotNull();
        await Assert.That(loads).IsEqualTo(Reloaded);
    }
}
