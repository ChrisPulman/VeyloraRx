// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Search;

namespace VeyloraRx.Search.Tests;

/// <summary>Exercises bounded live file searches while the watcher continues to receive events.</summary>
public sealed class DriveVisitTests
{
    /// <summary>More candidates than one callback batch or the result cap.</summary>
    private const int Entries = 100;

    /// <summary>Maximum wait for an independent writer to acquire the watcher lock.</summary>
    private const int TimeoutSeconds = 5;

    /// <summary>Verifies sparse queries, late matches and allocation-free warm filtering.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task VisitStopsAfterLateMatch()
    {
        using var fixture = new DriveUpdatesFixture();
        var updates = await PopulateAsync(fixture);
        var last = Path.Join(fixture.Root.FullName, "item99.txt");
        var count = 0;
        bool Accept(string path)
        {
            count++;
            return path != last;
        }

        Func<string, bool> visit = Accept;
        Func<bool> current = static () => false;
        await Assert.That(updates.Visit("unmatched", visit, current, CancellationToken.None)).IsTrue();
        await Assert.That(count).IsEqualTo(0);
        await Assert.That(updates.Visit("ITEM", visit, current, CancellationToken.None)).IsTrue();
        await Assert.That(count).IsEqualTo(Entries);
        count = 0;
        var before = GC.GetAllocatedBytesForCurrentThread();
        var valid = updates.Visit("ITEM", visit, current, CancellationToken.None);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        await Assert.That(valid).IsTrue();
        await Assert.That(allocated).IsEqualTo(0);
        await Assert.That(count).IsEqualTo(Entries);
    }

    /// <summary>Interrupts a sparse scan even when no candidate reaches the expensive predicate.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task VisitCancelsBetweenBatches()
    {
        using var fixture = new DriveUpdatesFixture();
        var updates = await PopulateAsync(fixture);
        using var cancellation = new CancellationTokenSource();
        const int SecondBatch = 2;
        var calls = 0;
        bool Cancel(string path)
        {
            calls++;
            cancellation.Cancel();
            return path.Length > 0;
        }

        await Assert.That(() => updates.Visit(string.Empty, Cancel, static () => false, cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(calls).IsEqualTo(1);
        calls = 0;
        bool Obsolete()
        {
            calls++;
            return calls > 1;
        }

        await Assert.That(updates.Visit("absent", static _ => true, Obsolete, CancellationToken.None)).IsFalse();
        await Assert.That(calls).IsEqualTo(SecondBatch);
        bool Change()
        {
            fixture.Watch.Changed(Path.Join(fixture.Root.FullName, "new.txt"));
            return false;
        }

        await Assert.That(updates.Visit("absent", static _ => true, Change, CancellationToken.None)).IsFalse();
    }

    /// <summary>Permits a concurrent rename during a slow predicate and rejects the outdated result.</summary>
    /// <param name="stop">Whether the predicate has already reached its result cap.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task VisitYieldsToRename(bool stop)
    {
        using var fixture = new DriveUpdatesFixture();
        var updates = await PopulateAsync(fixture);
        var renamed = Path.Join(fixture.Root.FullName, "renamed.txt");
        var old = string.Empty;
        var completed = false;
        bool Visit(string path)
        {
            if (old.Length == 0)
            {
                old = path;
                var worker = new Thread(() =>
                {
                    fixture.Watch.Renamed(path, renamed);
                });
                worker.Start();
                completed = worker.Join(TimeSpan.FromSeconds(TimeoutSeconds));
            }

            return !stop;
        }

        await Assert.That(updates.Visit("item", Visit, static () => false, CancellationToken.None)).IsFalse();
        await Assert.That(completed).IsTrue();
        await Assert.That(updates.Contains(old)).IsTrue();
        await Assert.That(updates.Contains(renamed)).IsTrue();
    }

    /// <summary>Rejects failed overlays including failure during the last callback.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task VisitRejectsOverflow()
    {
        using var fixture = new DriveUpdatesFixture();
        var updates = await PopulateAsync(fixture);
        bool Fail(string path)
        {
            fixture.Watch.Failed();
            return path.Length > 0;
        }

        await Assert.That(updates.Visit("item", Fail, static () => false, CancellationToken.None)).IsFalse();
        await Assert.That(updates.Visit(string.Empty, static _ => true, static () => false, CancellationToken.None)).IsFalse();
    }

    /// <summary>Publishes synthetic metadata without creating a file per name.</summary>
    /// <param name="fixture">Controlled change source.</param>
    /// <returns>Ready overlay.</returns>
    private static async Task<DriveUpdates> PopulateAsync(DriveUpdatesFixture fixture)
    {
        fixture.Attributes = path => path == fixture.Root.FullName ? FileAttributes.Directory : FileAttributes.Normal;
        var updates = await fixture.StartAsync();
        for (var i = 0; i < Entries; i++)
        {
            fixture.Watch.Changed(Path.Join(fixture.Root.FullName, $"item{i}.txt"));
        }

        var matches = new List<string>(Entries);
        while (matches.Count < Entries)
        {
            await fixture.ChangedAsync();
            matches.Clear();
            updates.Find(string.Empty, matches, Entries);
        }

        return updates;
    }
}
