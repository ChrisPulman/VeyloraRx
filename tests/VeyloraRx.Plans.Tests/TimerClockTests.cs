// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Plans;

namespace VeyloraRx.Plans.Tests;

/// <summary>Verifies countdowns across changes to the wall clock.</summary>
public sealed class TimerClockTests
{
    /// <summary>Expires a batch after sleep, keeping later deadlines and appointments pending.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task WakeAfterRestart()
    {
        const int NextDay = 2;
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.json");
        var clock = new TestClock();
        var book = new PlanBook(path, clock);
        await Assert.That(book.Execute("timer 1 first")).IsTrue();
        await Assert.That(book.Execute("timer 1 second")).IsTrue();
        await Assert.That(book.Execute("timer 1500 later")).IsTrue();
        await Assert.That(book.Execute("+ meeting tomorrow all-day daily")).IsTrue();
        var reads = clock.Reads;
        var rows = book.Rows;
        await Assert.That(clock.Reads).IsEqualTo(reads + 1);
        await Assert.That(rows[0].Remaining).IsEqualTo(rows[1].Remaining);
        book = new(path, clock);
        clock.Advance(TimeSpan.FromDays(1));
        reads = clock.Reads;
        book.Tick();
        await Assert.That(clock.Reads).IsEqualTo(reads + 1);
        rows = new PlanBook(path, clock).Rows;
        await Assert.That(rows[0].IsCompleted).IsTrue();
        await Assert.That(rows[1].IsCompleted).IsTrue();
        await Assert.That(rows[2].Remaining).IsEqualTo(TimeSpan.FromHours(1));
        await Assert.That(rows[3].IsCompleted).IsFalse();
        clock.Advance(TimeSpan.FromHours(1));
        book.Tick();
        reads = clock.Reads;
        book.Tick();
        await Assert.That(book.Rows[2].IsCompleted).IsTrue();
        await Assert.That(clock.Reads).IsEqualTo(reads);
        book.Complete(rows[3].Id);
        await Assert.That(book.Rows[3].DueAt).IsEqualTo(DateTimeOffset.UnixEpoch.AddDays(NextDay));
        File.Delete(path);
    }

    /// <summary>Preserves an adjusted deadline across restart and handles older records without durations.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task BackwardJump()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.json");
        var clock = new TestClock();
        await File.WriteAllTextAsync(path, """[{"Kind":2,"DueAt":"1970-01-01T00:01:00Z"}]""");
        var book = new PlanBook(path, clock);
        await Assert.That(book.Rows[0].Remaining).IsEqualTo(TimeSpan.FromMinutes(1));
        await Assert.That(book.Execute("timer 1 short")).IsTrue();
        var adjusted = TimeSpan.FromHours(1) + TimeSpan.FromMinutes(1);
        clock.Advance(-TimeSpan.FromHours(1));
        var timer = book.Rows[1];
        await Assert.That(timer.Remaining).IsEqualTo(adjusted);
        book.Pause(timer.Id);
        clock.Advance(TimeSpan.FromDays(1));
        book = new(path, clock);
        book.Tick();
        await Assert.That(book.Rows[1].Remaining).IsEqualTo(adjusted);
        book.Resume(timer.Id);
        clock.Advance(adjusted);
        book.Tick();
        await Assert.That(book.Rows[1].IsCompleted).IsTrue();
        File.Delete(path);
    }
}
