// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Windows;

namespace VeyloraRx.Tests;

/// <summary>Checks bounded asynchronous discovery, cache lifetime and safe disposal.</summary>
public sealed class ApplicationIconTests
{
    /// <summary>The small image size used by native rows.</summary>
    private const int Small = 24;

    /// <summary>The large preview size.</summary>
    private const int Large = 48;

    /// <summary>Limits asynchronous tests without relying on sleeps.</summary>
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(10);

    /// <summary>Only browser-exclusive entries retire, including pending requests and late native results.</summary>
    /// <returns>Shared handle lifetime and queue checks.</returns>
    [Test]
    public async Task RetireBrowserImages()
    {
        const string Shared = "shared.exe";
        const string Preview = "preview.ico";
        const string Pending = "pending.lnk";
        const string Blocked = "blocked.ico";
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var released = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var resume = new ManualResetEventSlim();
        using var ready = new SemaphoreSlim(0);
        var loads = new List<string>();
        using var icons = new ApplicationIcons(
            (_, path, _) =>
            {
                loads.Add(path);
                if (path != Blocked)
                {
                    return new(1, static _ => true);
                }

                started.SetResult();
                _ = resume.Wait(Deadline);
                return new(1, _ => released.TrySetResult());
            },
            () => _ = ready.Release());
        foreach (var path in new[] { Shared, Preview, Pending })
        {
            _ = icons.Get(null, path, Small, 0, fileOnly: true);
            await Assert.That(await ready.WaitAsync(Deadline)).IsTrue();
        }

        var shared = icons.Get(null, Shared, Small, 0);
        var preview = icons.Peek(null, Preview, Small, fileOnly: true);
        var promoted = icons.Peek(null, Pending, Small);
        _ = icons.Get(null, Blocked, Small, 0, fileOnly: true);
        await started.Task.WaitAsync(Deadline);
        _ = icons.Get(null, Pending, Large, 0, fileOnly: true);
        _ = icons.Get(null, Shared, Small, 0, fileOnly: true);
        icons.ReleaseFileIcons();
        resume.Set();
        await released.Task.WaitAsync(Deadline);
        _ = icons.Get(null, Shared, Large, 0);
        await Assert.That(await ready.WaitAsync(Deadline)).IsTrue();
        await Assert.That(preview!.IsClosed).IsTrue();
        await Assert.That(shared!.IsClosed).IsFalse();
        await Assert.That(promoted!.IsClosed).IsFalse();
        await Assert.That(icons.Peek(null, Preview, Small)).IsNull();
        await Assert.That(icons.Peek(null, Pending, Large)).IsNull();
        await Assert.That(string.Join('|', loads)).IsEqualTo($"{Shared}|{Preview}|{Pending}|{Blocked}|{Shared}");
    }

    /// <summary>Proves repeated drawing reuses the owned handle without allocating.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task ReusesUntilEvicted()
    {
        const int Iterations = 1024;
        const string Path = "resident.exe";
        using var ready = new SemaphoreSlim(0);
        var releases = 0;
        var loads = 0;
        using var icons = new ApplicationIcons(
            (_, _, _) =>
            {
                loads++;
                return new(1, _ =>
                {
                    releases++;
                    return true;
                });
            },
            () => _ = ready.Release());
        var window = new WindowItem(1, 1, "Original", "app", Path, false, false);
        await Assert.That(icons.Get(window, Path, Small, 0)).IsNull();
        await Assert.That(await ready.WaitAsync(Deadline)).IsTrue();
        var renamed = window with { Title = "Updated", IsActive = true };
        var first = icons.Get(renamed, Path, Small, 0);
        await Assert.That(first).IsNotNull();
        var last = first;
        var start = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < Iterations; i++)
        {
            last = icons.Get(renamed, Path, Small, 0);
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - start;
        await Assert.That(allocated).IsEqualTo(0L);
        await Assert.That(ReferenceEquals(first, last)).IsTrue();
        await Assert.That(loads).IsEqualTo(1);
        await Assert.That(icons.Get(renamed, Path, Small, long.MaxValue)).IsNull();
        await Assert.That(await ready.WaitAsync(Deadline)).IsTrue();
        await Assert.That(first!.IsClosed).IsTrue();
        await Assert.That(releases).IsEqualTo(1);
        await Assert.That(icons.Get(renamed, Path, Large, 0)).IsNull();
        await Assert.That(await ready.WaitAsync(Deadline)).IsTrue();
        await Assert.That(icons.Get(renamed with { ProcessStartTime = 1 }, Path, Large, 0)).IsNull();
        await Assert.That(await ready.WaitAsync(Deadline)).IsTrue();
        icons.Clear();
        await Assert.That(releases).IsEqualTo(loads);
    }

    /// <summary>Evicts old work while a worker is stalled and closes a stale result exactly once.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task DropsDisplacedRequests()
    {
        const int Capacity = 128;
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var released = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var resume = new ManualResetEventSlim();
        using var ready = new SemaphoreSlim(0);
        var sent = 0;
        using var icons = new ApplicationIcons(
            (_, path, _) =>
            {
                if (path.Length != 0)
                {
                    return new(1, static _ => true);
                }

                started.SetResult();
                _ = resume.Wait(Deadline);
                return new(1, _ => released.TrySetResult());
            },
            () =>
            {
                sent++;
                _ = ready.Release();
            });
        _ = icons.Get(null, string.Empty, Small, 0);
        await started.Task.WaitAsync(Deadline);
        for (var i = 0; i <= Capacity; i++)
        {
            _ = icons.Get(null, i.ToString(System.Globalization.CultureInfo.InvariantCulture), Small, 0);
        }

        resume.Set();
        await released.Task.WaitAsync(Deadline);
        for (var i = 0; i < Capacity; i++)
        {
            await Assert.That(await ready.WaitAsync(Deadline)).IsTrue();
        }

        await Assert.That(sent).IsEqualTo(Capacity);
        await Assert.That(icons.Get(null, "0", Small, 0)).IsNull();
    }

    /// <summary>Protects the window thread and the next request from failed providers.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task FailedImageBacksOff()
    {
        const string Missing = "missing.exe";
        var attempts = 0;
        using var ready = new SemaphoreSlim(0);
        using var icons = new ApplicationIcons(
            (_, path, _) =>
            {
                if (path == Missing)
                {
                    attempts++;
                    throw new IOException();
                }

                return new(1, static _ => true);
            },
            () => _ = ready.Release());
        _ = icons.Get(null, Missing, Small, 0);
        _ = icons.Get(null, "working", Small, 0);
        await Assert.That(await ready.WaitAsync(Deadline)).IsTrue();
        await Assert.That(SpinWait.SpinUntil(() => Volatile.Read(ref attempts) == 1, Deadline)).IsTrue();
        await Assert.That(icons.Get(null, Missing, Small, 0)).IsNull();
        await Assert.That(attempts).IsEqualTo(1);
    }

    /// <summary>Detaches a pending failure and denies new work after the session closes.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task IgnoresLateMisses()
    {
        using var resume = new ManualResetEventSlim();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var icons = new ApplicationIcons(
            (_, path, _) =>
            {
                if (path.Length != 0)
                {
                    return new(1, static _ => true);
                }

                started.SetResult();
                _ = resume.Wait(Deadline);
                return null;
            },
            () => done.TrySetResult());
        using (icons)
        {
            _ = icons.Get(null, string.Empty, Small, 0);
            await started.Task.WaitAsync(Deadline);
            icons.Clear();
            _ = icons.Get(null, "new session", Small, 0);
            resume.Set();
            await done.Task.WaitAsync(Deadline);
        }

        await Assert.That(icons.Get(null, string.Empty, Large, 0)).IsNull();
    }
}
