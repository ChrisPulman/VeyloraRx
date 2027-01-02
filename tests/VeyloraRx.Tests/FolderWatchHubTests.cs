// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Tests;

/// <summary>Checks the lifetime and notification boundaries of shared folder watches.</summary>
public sealed class FolderWatchHubTests
{
    /// <summary>First case-sensitive path.</summary>
    private const string FirstPath = @"C:\Folder";

    /// <summary>Directory shared across observers.</summary>
    private const string SharedPath = "folder";

    /// <summary>Shares one observation for identical paths and keeps case-distinct paths independent.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task SubscribersShareOnlyTheExactPath()
    {
        const int Two = 2;
        var watches = new List<ObservedWatch>();
        var hub = new FolderWatchHub((path, changed, failed) => Observe(watches, path, changed, failed));
        var firstChanges = 0;
        var secondChanges = 0;
        var distinctChanges = 0;
        var first = hub.Subscribe(FirstPath, () => firstChanges++, static () => { });
        var second = hub.Subscribe(FirstPath + @"\", () => secondChanges++, static () => { });
        var distinct = hub.Subscribe(@"C:\folder", () => distinctChanges++, static () => { });

        await Assert.That(watches.Count).IsEqualTo(Two);
        await Assert.That(watches[0].Path).IsEqualTo(FirstPath);
        await Assert.That(watches[1].Path).IsEqualTo(@"C:\folder");
        watches[0].Change();
        await Assert.That(firstChanges).IsEqualTo(1);
        await Assert.That(secondChanges).IsEqualTo(1);
        await Assert.That(distinctChanges).IsZero();

        first.Dispose();
        first.Dispose();
        await Assert.That(watches[0].Disposals).IsZero();
        watches[0].Change();
        watches[1].Change();
        await Assert.That(firstChanges).IsEqualTo(1);
        await Assert.That(secondChanges).IsEqualTo(Two);
        await Assert.That(distinctChanges).IsEqualTo(1);

        second.Dispose();
        second.Dispose();
        await Assert.That(watches[0].Disposals).IsEqualTo(1);
        await Assert.That(watches[1].Disposals).IsZero();
        watches[0].Change();
        await Assert.That(secondChanges).IsEqualTo(Two);
        distinct.Dispose();
        await Assert.That(watches[1].Disposals).IsEqualTo(1);
    }

    /// <summary>Retires a failed generation before reporting failure and ignores its late callbacks.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task FailureAllowsImmediateReplacement()
    {
        const int Two = 2;
        var watches = new List<ObservedWatch>();
        var hub = new FolderWatchHub((path, changed, failed) => Observe(watches, path, changed, failed));
        var firstFailures = 0;
        var secondFailures = 0;
        var oldChanges = 0;
        var replacementChanges = 0;
        IDisposable? replacement = null;
        var first = hub.Subscribe(SharedPath, () => oldChanges++, () =>
        {
            firstFailures++;
            replacement = hub.Subscribe(SharedPath, () => replacementChanges++, static () => { });
        });
        var second = hub.Subscribe(SharedPath, () => oldChanges++, () => secondFailures++);

        try
        {
            watches[0].Fail();
            await Assert.That(firstFailures).IsEqualTo(1);
            await Assert.That(secondFailures).IsEqualTo(1);
            await Assert.That(watches.Count).IsEqualTo(Two);
            watches[0].Change();
            watches[0].Fail();
            watches[1].Change();
            await Assert.That(oldChanges).IsZero();
            await Assert.That(firstFailures).IsEqualTo(1);
            await Assert.That(secondFailures).IsEqualTo(1);
            await Assert.That(replacementChanges).IsEqualTo(1);

            first.Dispose();
            second.Dispose();
            await Assert.That(watches[1].Disposals).IsZero();
            watches[1].Change();
            await Assert.That(replacementChanges).IsEqualTo(Two);
        }
        finally
        {
            replacement?.Dispose();
        }

        await Assert.That(watches[0].Disposals).IsEqualTo(1);
        await Assert.That(watches[1].Disposals).IsEqualTo(1);
    }

    /// <summary>Does not retain a partially constructed watch when the observer factory throws.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task FailedFactoryCanRetry()
    {
        const int Two = 2;
        var watches = new List<ObservedWatch>();
        var attempts = 0;
        var hub = new FolderWatchHub((path, changed, failed) =>
        {
            attempts++;
            return attempts == 1 ? throw new IOException("Watch unavailable") : Observe(watches, path, changed, failed);
        });
        await Assert.That(() => hub.Subscribe(SharedPath, static () => { }, static () => { })).Throws<IOException>();
        var changes = 0;
        var retry = hub.Subscribe(SharedPath, () => changes++, static () => { });
        watches[0].Change();
        await Assert.That(attempts).IsEqualTo(Two);
        await Assert.That(watches.Count).IsEqualTo(1);
        await Assert.That(changes).IsEqualTo(1);
        retry.Dispose();
        await Assert.That(watches[0].Disposals).IsEqualTo(1);
    }

    /// <summary>Measures hot delivery through the shared signal after subscription and warmup.</summary>
    /// <returns>The delivery count and managed allocation assertions.</returns>
    [Test]
    public async Task SharedWatchSteadyDelivery()
    {
        const int Repetitions = 4096;
        var watches = new List<ObservedWatch>();
        var hub = new FolderWatchHub((path, changed, failed) => Observe(watches, path, changed, failed));
        var left = 0;
        var right = 0;
        using var first = hub.Subscribe(SharedPath, () => left++, static () => { });
        using var second = hub.Subscribe(SharedPath, () => right++, static () => { });
        var watch = watches[0];
        watch.Change();
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var index = 0; index < Repetitions; index++)
        {
            watch.Change();
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        await Assert.That(watches.Count).IsEqualTo(1);
        await Assert.That(left).IsEqualTo(Repetitions + 1);
        await Assert.That(right).IsEqualTo(left);
        await Assert.That(allocated).IsEqualTo(0L);
    }

    /// <summary>Overlaps registration on one blocked path with an independent path.</summary>
    /// <returns>The registration and delivery assertions.</returns>
    [Test]
    public async Task ConcurrentWatchActivation()
    {
        const int TimeoutSeconds = 10;
        var timeout = TimeSpan.FromSeconds(TimeoutSeconds);
        using var proceed = new ManualResetEventSlim();
        var starting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var starts = 0;
        var released = false;
        var calls = 0;
        ObservedWatch? shared = null;
        var hub = new FolderWatchHub((path, changed, failed) =>
        {
            var observer = new ObservedWatch(path, changed, failed);
            if (path == SharedPath)
            {
                _ = Interlocked.Increment(ref starts);
                shared = observer;
                _ = starting.TrySetResult();
                released = proceed.Wait(timeout);
            }

            return observer;
        });

        IDisposable Subscribe() => hub.Subscribe(SharedPath, () => calls++, static () => { });
        var first = Task.Run(Subscribe);
        await starting.Task.WaitAsync(timeout);
        var second = Task.Run(Subscribe);
        try
        {
            using var other = hub.Subscribe(FirstPath, static () => { }, static () => { });
            await Assert.That(proceed.IsSet).IsFalse();
        }
        finally
        {
            proceed.Set();
        }

        using var left = await first.WaitAsync(timeout);
        using var right = await second.WaitAsync(timeout);
        shared!.Change();
        const int Listeners = 2;
        await Assert.That(released).IsTrue();
        await Assert.That(starts).IsEqualTo(1);
        await Assert.That(calls).IsEqualTo(Listeners);
    }

    /// <summary>Creates an observable watch without accessing the filesystem.</summary>
    /// <param name="watches">Created native observations.</param>
    /// <param name="path">Requested directory.</param>
    /// <param name="changed">Change callback.</param>
    /// <param name="failed">Failure callback.</param>
    /// <returns>The observation lease.</returns>
    private static ObservedWatch Observe(List<ObservedWatch> watches, string path, Action changed, Action failed)
    {
        var watch = new ObservedWatch(path, changed, failed);
        watches.Add(watch);
        return watch;
    }

    /// <summary>Captures callbacks so tests can deliver them after disposal.</summary>
    /// <param name="path">Requested directory.</param>
    /// <param name="changed">Change callback.</param>
    /// <param name="failed">Failure callback.</param>
    private sealed class ObservedWatch(string path, Action changed, Action failed) : IDisposable
    {
        /// <summary>Gets the exact requested path.</summary>
        internal string Path { get; } = path;

        /// <summary>Gets the number of releases.</summary>
        internal int Disposals { get; private set; }

        /// <inheritdoc/>
        public void Dispose() => Disposals++;

        /// <summary>Raises a change, including after release.</summary>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        internal void Change() => changed();

        /// <summary>Raises a failure, including after release.</summary>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        internal void Fail() => failed();
    }
}
