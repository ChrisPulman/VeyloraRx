// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using VeyloraRx.Plans;

namespace VeyloraRx.Plans.Tests;

/// <summary>Verifies calendar scheduling and restart behavior.</summary>
public sealed class PlanRecurrenceTests
{
    /// <summary>Running deadlines catch up after restart while paused timers retain their duration.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task SleepAndRestartRespectTimerState()
    {
        var path = Path.Combine(Path.GetTempPath(), $"veylorarx-plans-{Guid.NewGuid()}.json");
        var clock = new TestClock();
        var book = new PlanBook(path, clock);
        await Assert.That(book.Execute("timer 1 running")).IsTrue();
        await Assert.That(book.Execute("timer 1 paused")).IsTrue();
        book.Pause(book.Rows[1].Id);
        clock.Advance(TimeSpan.FromDays(1));
        book = new(path, clock);
        book.Tick();
        await Assert.That(book.Rows[0].IsCompleted).IsTrue();
        await Assert.That(book.Rows[1].Remaining).IsEqualTo(TimeSpan.FromMinutes(1));
        book.Resume(book.Rows[1].Id);
        clock.Advance(TimeSpan.FromMinutes(-1));
        const int RemainingAfterClockAdjustment = 2;
        await Assert.That(book.Rows[1].Remaining).IsEqualTo(TimeSpan.FromMinutes(RemainingAfterClockAdjustment));
        File.Delete(path);
    }

    /// <summary>Completing a recurring item skips missed occurrences after sleep.</summary>
    /// <param name="suffix">The command suffix.</param>
    /// <param name="expected">The next scheduled date.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments("daily", "1970-02-11")]
    [Arguments("weekly", "1970-02-12")]
    [Arguments("monthly", "1970-03-01")]
    public async Task CompletionSkipsMissedOccurrences(string suffix, string expected)
    {
        var path = Path.Combine(Path.GetTempPath(), $"veylorarx-plans-{Guid.NewGuid()}.json");
        var clock = new TestClock();
        var book = new PlanBook(path, clock);
        await Assert.That(book.Execute($"+ exercise {suffix}")).IsTrue();
        await Assert.That(book.Rows[0].Kind).IsEqualTo(PlanKind.Todo);
        const int SleepDays = 40;
        clock.Advance(TimeSpan.FromDays(SleepDays));
        book.Tick();
        await Assert.That(book.Rows[0].IsCompleted).IsFalse();
        book.Complete(book.Rows[0].Id);
        await Assert.That(book.Rows[0].DueAt!.Value.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)).IsEqualTo(expected);
        await Assert.That(book.Rows[0].IsCompleted).IsFalse();
        var restored = new PlanBook(path, clock);
        await Assert.That(restored.Rows[0]).IsEqualTo(book.Rows[0]);
        File.Delete(path);
    }

    /// <summary>Month-end recurrence keeps its original day after a shorter month.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task AllDayMonthEndPersists()
    {
        var path = Path.Combine(Path.GetTempPath(), $"veylorarx-plans-{Guid.NewGuid()}.json");
        var clock = new TestClock();
        var book = new PlanBook(path, clock);
        await Assert.That(book.Execute("+ accounts 1970-01-31 all-day monthly")).IsTrue();
        await Assert.That(book.Rows[0].DisplaySchedule).IsEqualTo("1970-01-31 all-day Monthly");
        book.Complete(book.Rows[0].Id);
        const int FebruaryEnd = 28;
        await Assert.That(book.Rows[0].DueAt!.Value.Day).IsEqualTo(FebruaryEnd);
        book = new(path, clock);
        book.Complete(book.Rows[0].Id);
        const int MonthEnd = 31;
        await Assert.That(book.Rows[0].DueAt!.Value.Day).IsEqualTo(MonthEnd);
        const int March = 3;
        await Assert.That(book.Rows[0].DueAt!.Value.Month).IsEqualTo(March);
        await Assert.That(book.Rows[0].Kind).IsEqualTo(PlanKind.Appointment);
        File.Delete(path);
    }

    /// <summary>Accepts all-day tomorrow and preserves ordinary suffix words.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task ScheduleInputAndDisplay()
    {
        var path = Path.Combine(Path.GetTempPath(), $"veylorarx-plans-{Guid.NewGuid()}.json");
        var book = new PlanBook(path, new TestClock());
        await Assert.That(book.Execute("+ holiday tomorrow all-day weekly")).IsTrue();
        await Assert.That(book.Rows[0].IsAllDay).IsTrue();
        await Assert.That(book.Execute("+ ordinary none")).IsTrue();
        await Assert.That(book.Rows[1].DisplaySchedule).IsEqualTo(string.Empty);
        await Assert.That(book.Execute("+ ordinary 99")).IsTrue();
        await Assert.That(book.Execute("+ ordinary all-day")).IsFalse();
        await Assert.That(book.Execute("+ ordinary 1")).IsTrue();
        await Assert.That(book.Rows[3].Title).IsEqualTo("ordinary 1");
        await Assert.That(book.Execute("+ meeting 1970-01-02 10:00 daily")).IsTrue();
        const int MeetingRow = 4;
        await Assert.That(book.Rows[MeetingRow].DisplaySchedule).IsEqualTo("1970-01-02 10:00 Daily");
        File.Delete(path);
    }

    /// <summary>Handles original or incomplete recurrence metadata safely.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task OptionalMetadataUsesOriginalDay()
    {
        var path = Path.Combine(Path.GetTempPath(), $"veylorarx-plans-{Guid.NewGuid()}.json");
        await File.WriteAllTextAsync(path, """[{"Title":"monthly","Recurrence":3,"DueAt":"1970-01-31T00:00:00Z"},{"Title":"undated","Recurrence":1}]""");
        var book = new PlanBook(path, new TestClock());
        book.Complete(book.Rows[0].Id);
        const int FebruaryEnd = 28;
        await Assert.That(book.Rows[0].DueAt!.Value.Day).IsEqualTo(FebruaryEnd);
        book.Complete(book.Rows[1].Id);
        await Assert.That(book.Rows[1].IsCompleted).IsTrue();
        File.Delete(path);
    }
}
