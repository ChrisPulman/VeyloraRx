// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using VeyloraRx.Plans;

namespace VeyloraRx.Plans.Tests;

/// <summary>Verifies persisted productivity items.</summary>
public sealed class PlanBookTests
{
    /// <summary>Exercises tasks, appointments and storage.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task TasksPersist()
    {
        var path = Path.Combine(Path.GetTempPath(), $"veylorarx-plans-{Guid.NewGuid()}.json");
        var book = new PlanBook(path);
        await Assert.That(book.Execute("+ buy tea")).IsTrue();
        await Assert.That(book.Execute("+ meeting tomorrow 15:00")).IsTrue();
        await Assert.That(book.Execute("+ dinner 2030-12-31 18:00")).IsTrue();
        await Assert.That(book.Rows[0].Title).IsEqualTo("buy tea");
        await Assert.That(book.Rows[1].Kind).IsEqualTo(PlanKind.Appointment);
        await Assert.That(book.Rows[2].Title).IsEqualTo("dinner");
        book.Complete(book.Rows[0].Id);
        var restored = new PlanBook(path);
        await Assert.That(restored.Rows[0].IsCompleted).IsTrue();
        restored.Pause(restored.Rows[1].Id);
        restored.Resume(restored.Rows[1].Id);
        restored.Restart(restored.Rows[1].Id);
        restored.Tick();
        restored.Delete(restored.Rows[0].Id);
        const int RemainingRows = 2;
        await Assert.That(restored.Rows.Count).IsEqualTo(RemainingRows);
        File.Delete(path);
    }

    /// <summary>Rejects ambiguous commands before modifying an existing plan or its snapshot.</summary>
    /// <param name="command">An entry with the wrong inferred type.</param>
    /// <param name="expected">Requested command type.</param>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    [Arguments("+ Missing date", PlanKind.Appointment)]
    [Arguments("+ Review tomorrow 25:00", PlanKind.Appointment)]
    [Arguments("+ Review 2099-02-30 10:00", PlanKind.Appointment)]
    [Arguments("+ Review2099-01-01 10:00", PlanKind.Appointment)]
    [Arguments("+ Review tomorrow 10:00", PlanKind.Todo)]
    [Arguments("+ Review daily", PlanKind.Appointment)]
    public async Task TypedPlanRejection(string command, PlanKind expected)
    {
        const int SavedCount = 2;
        var path = Path.Combine(Path.GetTempPath(), $"veylorarx-typed-{Guid.NewGuid():N}.json");
        try
        {
            var book = new PlanBook(path);
            await Assert.That(book.Execute("+ Keep", PlanKind.Todo)).IsTrue();
            var rows = book.Rows;
            var original = await File.ReadAllBytesAsync(path);
            await Assert.That(book.Execute(command, expected)).IsFalse();
            await Assert.That(ReferenceEquals(rows, book.Rows)).IsTrue();
            await Assert.That((await File.ReadAllBytesAsync(path)).AsSpan().SequenceEqual(original)).IsTrue();
            await Assert.That(book.Execute("+ Review tomorrow 10:00", PlanKind.Appointment)).IsTrue();
            var restored = new PlanBook(path);
            await Assert.That(restored.Rows.Count).IsEqualTo(SavedCount);
            await Assert.That(restored.Rows[1].Kind).IsEqualTo(PlanKind.Appointment);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Loads a null document as an empty book.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task NullDocumentIsEmpty()
    {
        var path = Path.Combine(Path.GetTempPath(), $"veylorarx-plans-{Guid.NewGuid()}.json");
        await File.WriteAllTextAsync(path, "null");
        var book = new PlanBook(path);
        await Assert.That(book.Rows.Count).IsEqualTo(0);
        File.Delete(path);
    }

    /// <summary>Preserves unparsed text as a task title.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task OrdinaryLongTitlesPersist()
    {
        var path = Path.Combine(Path.GetTempPath(), $"veylorarx-plans-{Guid.NewGuid()}.json");
        var book = new PlanBook(path);
        await Assert.That(book.Execute("+ meeting tomorrow later")).IsTrue();
        await Assert.That(book.Rows[0].Kind).IsEqualTo(PlanKind.Todo);
        await Assert.That(book.Rows[0].Title).IsEqualTo("meeting tomorrow later");
        File.Delete(path);
    }

    /// <summary>Displays durations longer than a day without wrapping hours.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task LongCountdown()
    {
        var path = Path.Combine(Path.GetTempPath(), $"veylorarx-plans-{Guid.NewGuid()}.json");
        var clock = new TestClock();
        var book = new PlanBook(path, clock);
        await Assert.That(book.Execute("timer 1500 long wait")).IsTrue();
        await Assert.That(book.Rows[0].Countdown).IsEqualTo("25:00:00");
        File.Delete(path);
    }

    /// <summary>Rejects invalid commands.</summary>
    /// <param name="command">An invalid input.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments("")]
    [Arguments("+")]
    [Arguments("nonsense")]
    [Arguments("timer x tea")]
    [Arguments("timer NaN tea")]
    [Arguments("timer 0.00000000001 tea")]
    [Arguments("timer 0 tea")]
    [Arguments("timer 525601 tea")]
    [Arguments("timer 1")]
    public async Task InvalidCommands(string command)
    {
        var book = new PlanBook(Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.json"));
        await Assert.That(book.Execute(command)).IsFalse();
        await Assert.That(book.Rows.Count).IsEqualTo(0);
    }

    /// <summary>Exercises countdown transitions.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task TimerTransitions()
    {
        const int ElapsedMinutes = 5;
        const int RemainingMinutes = 20;
        const int ExpiredMinutes = 21;
        const int OriginalMinutes = 25;
        var path = Path.Combine(Path.GetTempPath(), $"veylorarx-plans-{Guid.NewGuid()}.json");
        var clock = new TestClock();
        var book = new PlanBook(path, clock);
        await Assert.That(book.Execute("timer 25 tea")).IsTrue();
        var id = book.Rows[0].Id;
        await Assert.That(book.Rows[0].Countdown).IsEqualTo("00:25:00");
        book.Tick();
        book.Resume(id);
        clock.Advance(TimeSpan.FromMinutes(ElapsedMinutes));
        book.Pause(id);
        book.Pause(id);
        clock.Advance(TimeSpan.FromHours(1));
        book.Tick();
        await Assert.That(book.Rows[0].Remaining).IsEqualTo(TimeSpan.FromMinutes(RemainingMinutes));
        book.Resume(id);
        clock.Advance(TimeSpan.FromMinutes(ExpiredMinutes));
        book.Tick();
        book.Tick();
        await Assert.That(book.Rows[0].IsCompleted).IsTrue();
        book.Pause(id);
        book.Resume(id);
        book.Restart(id);
        await Assert.That(book.Rows[0].Remaining).IsEqualTo(TimeSpan.FromMinutes(OriginalMinutes));
        book.Complete(id);
        book.Delete(id);
        book.Complete(id);
        await Assert.That(book.Rows.Count).IsEqualTo(0);
        File.Delete(path);
    }
}
