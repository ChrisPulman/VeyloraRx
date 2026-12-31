// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace VeyloraRx.Plans.Tests;

/// <summary>Exercises zone-aware scheduling independently of the machine's current zone.</summary>
public sealed class PlanZoneTests
{
    /// <summary>Rejects unsupported zones, nonexistent times and out-of-range instants before writing.</summary>
    /// <param name="command">The invalid appointment.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments("+ demo tomorrow 08:00 tz:No such zone")]
    [Arguments("+ demo tz:UTC")]
    [Arguments("+ demo 2026-03-08 02:30 tz:Eastern Standard Time")]
    [Arguments("+ demo 0001-01-01 00:00 tz:Tokyo Standard Time")]
    [Arguments("+ demo 9999-12-31 23:59 tz:Eastern Standard Time")]
    public async Task RejectsInvalidAppointments(string command)
    {
        var path = Path.Combine(Path.GetTempPath(), $"veylorarx-plans-{Guid.NewGuid()}.json");
        var book = new PlanBook(path, new TestClock());
        await Assert.That(book.Execute(command)).IsFalse();
        await Assert.That(book.Rows.Count).IsEqualTo(0);
        await Assert.That(File.Exists(path)).IsFalse();
    }

    /// <summary>Verifies relative dates and skips the missing hour without shifting later meetings.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task ZonedTomorrowAndGapSurviveRestart()
    {
        var path = Path.Combine(Path.GetTempPath(), $"veylorarx-plans-{Guid.NewGuid()}.json");
        var clock = new TestClock();
        clock.Advance(DateTimeOffset.Parse("2026-03-07T01:00:00Z", CultureInfo.InvariantCulture) - DateTimeOffset.UnixEpoch);
        var book = new PlanBook(path, clock);
        await Assert.That(book.Execute("+ night shift tomorrow 02:30 daily tz:Eastern Standard Time")).IsTrue();
        book = new(path, clock);
        var first = book.Rows[0];
        await Assert.That(first.Title).IsEqualTo("night shift");
        await Assert.That(first.DisplaySchedule).IsEqualTo("2026-03-07 02:30 Daily Eastern Standard Time");
        await Assert.That(first.DueAt!.Value.ToString("zzz", CultureInfo.InvariantCulture)).IsEqualTo("-05:00");
        book.Complete(first.Id);
        var next = book.Rows[0];
        await Assert.That(next.DisplaySchedule).IsEqualTo("2026-03-09 02:30 Daily Eastern Standard Time");
        await Assert.That(next.DueAt!.Value.ToString("zzz", CultureInfo.InvariantCulture)).IsEqualTo("-04:00");
        File.Delete(path);
    }

    /// <summary>The second 01:30 is still pending at the first 01:45.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task RepeatedHourUsesLaterInstant()
    {
        var path = Path.Combine(Path.GetTempPath(), $"veylorarx-plans-{Guid.NewGuid()}.json");
        var clock = new TestClock();
        clock.Advance(DateTimeOffset.Parse("2026-11-01T05:45:00Z", CultureInfo.InvariantCulture) - DateTimeOffset.UnixEpoch);
        var book = new PlanBook(path, clock);
        await Assert.That(book.Execute("+ overlap 2026-10-31 01:30 daily tz:Eastern Standard Time")).IsTrue();
        book.Complete(book.Rows[0].Id);
        await Assert.That(book.Rows[0].DueAt!.Value.ToString("yyyy-MM-dd HH:mm zzz", CultureInfo.InvariantCulture)).IsEqualTo("2026-11-01 01:30 -05:00");
        File.Delete(path);
    }

    /// <summary>A missing system zone keeps the series intact and the calendar boundary ends it.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task PreservesUnknownZoneAndStopsAtCalendarLimit()
    {
        var path = Path.Combine(Path.GetTempPath(), $"veylorarx-plans-{Guid.NewGuid()}.json");
        await File.WriteAllTextAsync(path, """[{"Title":"travel","Recurrence":1,"ZoneId":"Missing zone","DueAt":"2026-01-31T00:00:00Z"}]""");
        var book = new PlanBook(path, new TestClock());
        book.Complete(book.Rows[0].Id);
        await Assert.That(book.Rows[0].IsCompleted).IsFalse();
        await Assert.That(book.Rows[0].DisplaySchedule).IsEqualTo("2026-01-31 00:00 Daily Missing zone");
        await Assert.That(book.Execute("+ final 9999-12-31 all-day monthly tz:UTC")).IsTrue();
        book.Complete(book.Rows[1].Id);
        await Assert.That(book.Rows[1].IsCompleted).IsTrue();
        File.Delete(path);
    }
}
