// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Windows;

namespace VeyloraRx.Tests;

/// <summary>Checks targeted invalidation of cached image thumbnails.</summary>
public sealed class ThumbnailRetryTests
{
    /// <summary>Physical size used for file thumbnails.</summary>
    private const int Large = 48;

    /// <summary>Physical size used for ordinary file icons.</summary>
    private const int Small = 24;

    /// <summary>Maximum time to wait for the bounded icon worker.</summary>
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(10);

    /// <summary>Refreshes only large image entries in the requested folder.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task RefreshImagesKeepsUnrelatedIcons()
    {
        const string Image = @"C:\Photos\One.PNG";
        const string Second = @"C:\Photos\Two.jpg";
        const string Nested = @"C:\Photos\Nested\Three.png";
        const string Sibling = @"C:\PhotosExtra\Four.png";
        const string Executable = @"C:\Photos\Viewer.exe";
        using var ready = new SemaphoreSlim(0);
        using var icons = new ApplicationIcons(
            static (_, _, _) => new ApplicationIcon(1, static _ => true),
            () => _ = ready.Release());

        async Task<ApplicationIcon?> Load(string path, int pixels)
        {
            _ = icons.Get(null, path, pixels, 0);
            await Assert.That(await ready.WaitAsync(Deadline)).IsTrue();
            return icons.Get(null, path, pixels, 0);
        }

        var first = await Load(Image, Large);
        var second = await Load(Second, Large);
        var small = await Load(Image, Small);
        var child = await Load(Nested, Large);
        var sibling = await Load(Sibling, Large);
        var executable = await Load(Executable, Large);
        await Assert.That(first).IsNotNull();
        await Assert.That(second).IsNotNull();
        await Assert.That(small).IsNotNull();
        await Assert.That(child).IsNotNull();
        await Assert.That(sibling).IsNotNull();
        await Assert.That(executable).IsNotNull();

        icons.RefreshImages(string.Empty);
        await Assert.That(first!.IsClosed).IsFalse();
        icons.RefreshImages(@"C:\PHOTOS\");
        await Assert.That(first.IsClosed).IsTrue();
        await Assert.That(second!.IsClosed).IsTrue();
        await Assert.That(small!.IsClosed).IsFalse();
        await Assert.That(child!.IsClosed).IsFalse();
        await Assert.That(sibling!.IsClosed).IsFalse();
        await Assert.That(executable!.IsClosed).IsFalse();
        await Assert.That(ReferenceEquals(small, icons.Get(null, Image, Small, 0))).IsTrue();
        await Assert.That(ReferenceEquals(child, icons.Get(null, Nested, Large, 0))).IsTrue();
        await Assert.That(ReferenceEquals(sibling, icons.Get(null, Sibling, Large, 0))).IsTrue();
        await Assert.That(ReferenceEquals(executable, icons.Get(null, Executable, Large, 0))).IsTrue();
        await Assert.That(icons.Get(null, Image, Large, 0)).IsNull();
        await Assert.That(await ready.WaitAsync(Deadline)).IsTrue();
        await Assert.That(icons.Get(null, Image, Large, 0)).IsNotNull();
    }

    /// <summary>Promotes a redrawn item and advances past a refreshed video while another lookup is busy.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task DrainsVisibleRequestsAfterRefresh()
    {
        const string Video = @"C:\Clips\scene.mp4";
        const string Older = @"C:\Other\first.png";
        const string Newer = @"C:\Other\second.jpg";
        const string Busy = "busy.exe";
        using var resume = new ManualResetEventSlim();
        using var ready = new SemaphoreSlim(0);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var order = new List<string>();
        using var icons = new ApplicationIcons(
            (_, path, _) =>
            {
                order.Add(path);
                if (path == Busy)
                {
                    started.SetResult();
                    _ = resume.Wait(Deadline);
                }

                return new ApplicationIcon(1, static _ => true);
            },
            () => _ = ready.Release());
        _ = icons.Get(null, Busy, Large, 0);
        await started.Task.WaitAsync(Deadline);
        _ = icons.Get(null, Older, Large, 0);
        _ = icons.Get(null, Newer, Large, 0);
        _ = icons.Get(null, Busy, Large, 0);
        _ = icons.Get(null, Older, Large, 0);
        _ = icons.Get(null, Video, Large, 0);
        icons.RefreshImages(@"C:\Clips");
        resume.Set();
        foreach (var expected in new[] { Busy, Older, Newer })
        {
            await Assert.That(await ready.WaitAsync(Deadline)).IsTrue();
            await Assert.That(icons.Get(null, expected, Large, 0)).IsNotNull();
        }

        await Assert.That(string.Join('|', order)).IsEqualTo($"{Busy}|{Older}|{Newer}");
    }

    /// <summary>Discards a thumbnail already loading when its folder is refreshed.</summary>
    /// <param name="image">Path being refreshed.</param>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    [Arguments(@"C:\Photos\Late.png")]
    [Arguments(@"C:\Photos\Late.xlsx")]
    [Arguments(@"C:\Photos\Late.dng")]
    public async Task RefreshImagesDiscardsLateResult(string image)
    {
        const int ExpectedAttempts = 2;
        const string Folder = @"C:\Photos";
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var released = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var resume = new ManualResetEventSlim();
        using var ready = new SemaphoreSlim(0);
        var attempts = 0;
        using var icons = new ApplicationIcons(
            (_, _, _) =>
            {
                if (Interlocked.Increment(ref attempts) != 1)
                {
                    return new ApplicationIcon(1, static _ => true);
                }

                started.SetResult();
                _ = resume.Wait(Deadline);
                return new ApplicationIcon(1, _ => released.TrySetResult());
            },
            () => _ = ready.Release());

        _ = icons.Get(null, image, Large, 0);
        await started.Task.WaitAsync(Deadline);
        icons.RefreshImages(Folder);
        _ = icons.Get(null, image, Large, 0);
        resume.Set();
        await released.Task.WaitAsync(Deadline);
        await Assert.That(await ready.WaitAsync(Deadline)).IsTrue();
        await Assert.That(attempts).IsEqualTo(ExpectedAttempts);
        await Assert.That(icons.Get(null, image, Large, 0)).IsNotNull();
    }
}
