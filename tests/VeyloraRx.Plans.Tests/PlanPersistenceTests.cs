// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Text.Json;

namespace VeyloraRx.Plans.Tests;

/// <summary>Verifies damaged-file recovery and the original persistence schema.</summary>
public sealed class PlanPersistenceTests
{
    /// <summary>Failed saves restore every mutation and allow later saves without leaking edits.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task FailedEditsRestoreMemory()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"veylorarx-plans-{Guid.NewGuid()}");
        _ = Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "plans.json");
        var clock = new TestClock();
        var book = new PlanBook(path, clock);
        await Assert.That(book.Execute("+ recurring 1970-01-31 12:00 monthly")).IsTrue();
        await Assert.That(book.Execute("timer 1 first")).IsTrue();
        await Assert.That(book.Execute("timer 1 second")).IsTrue();
        var recurring = book.Rows[0].Id;
        var first = book.Rows[1].Id;
        const int ExpiredMinutes = 2;
        const int ExpectedRows = 3;
        await CheckBlocked(book, path, () => book.Execute("+ blocked"));
        await CheckBlocked(book, path, () => book.Execute("timer 2 blocked"));
        await CheckBlocked(book, path, () => book.Complete(recurring));
        await CheckBlocked(book, path, () => book.Pause(first));
        await CheckBlocked(book, path, () => book.Restart(first));
        await CheckBlocked(book, path, () => book.Delete(first));
        await CheckBlocked(book, path, () => book.Delete(Guid.NewGuid()));
        book.Pause(first);
        await CheckBlocked(book, path, () => book.Resume(first));
        book.Resume(first);
        clock.Advance(TimeSpan.FromMinutes(ExpiredMinutes));
        await CheckBlocked(book, path, book.Tick);
        await Assert.That(book.Rows[1].IsCompleted).IsFalse();
        await Assert.That(book.Rows[2].IsCompleted).IsFalse();
        book.Tick();
        await Assert.That(book.Rows[1].IsCompleted).IsTrue();
        await Assert.That(book.Rows[2].IsCompleted).IsTrue();
        var restored = new PlanBook(path, clock);
        await Assert.That(restored.Rows.Count).IsEqualTo(ExpectedRows);
        await Assert.That(restored.Rows[0].IsCompleted).IsFalse();
        await Assert.That(restored.Rows[1].IsCompleted).IsTrue();
        await Assert.That(restored.Rows[2].IsCompleted).IsTrue();
        File.Delete(path);
        Directory.Delete(directory);
    }

    /// <summary>A blocked atomic replacement preserves saved bytes and removes its temporary file.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task FailedReplacementPreservesSavedFile()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"veylorarx-plans-{Guid.NewGuid()}");
        _ = Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "plans.json");
        var book = new PlanBook(path, new TestClock());
        await Assert.That(book.Execute("+ saved")).IsTrue();
        var original = await File.ReadAllTextAsync(path);
        UnauthorizedAccessException? failure = null;
        await using (var held = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            try
            {
                _ = book.Execute("+ blocked");
            }
            catch (UnauthorizedAccessException exception)
            {
                failure = exception;
            }
        }

        await Assert.That(failure).IsNotNull();
        await Assert.That(await File.ReadAllTextAsync(path)).IsEqualTo(original);
        await Assert.That(Directory.GetFiles(directory, "*.tmp").Length).IsEqualTo(0);
        File.Delete(path);
        Directory.Delete(directory);
    }

    /// <summary>Preserves malformed bytes before allowing new saves.</summary>
    /// <param name="json">A damaged or invalid document.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments("")]
    [Arguments("broken")]
    [Arguments("[{\"Title\":\"unfinished")]
    [Arguments("{}")]
    [Arguments("[null]")]
    [Arguments("[{\"Id\":\"bad\"}]")]
    [Arguments("[{\"Duration\":null}]")]
    [Arguments("[{\"Duration\":\"invalid\"}]")]
    [Arguments("[{\"Duration\":\"999999999999.00:00:00\"}]")]
    [Arguments("[{\"Title\":true}]")]
    [Arguments("[{\"Recurrence\":99}]")]
    [Arguments("[{\"RecurrenceDay\":-1}]")]
    [Arguments("[{\"RecurrenceDay\":32}]")]
    public async Task DamagedFileIsPreserved(string json)
    {
        var path = Path.Combine(Path.GetTempPath(), $"veylorarx-plans-{Guid.NewGuid()}.json");
        await File.WriteAllTextAsync(path, json);
        var book = new PlanBook(path);
        await Assert.That(book.Rows.Count).IsEqualTo(0);
        await Assert.That(book.RecoveryFilePath).IsNotNull();
        await Assert.That(File.Exists(path)).IsFalse();
        var preserved = await File.ReadAllTextAsync(book.RecoveryFilePath!);
        await Assert.That(preserved).IsEqualTo(json);
        await Assert.That(book.Execute("+ recovered")).IsTrue();
        var restored = new PlanBook(path);
        await Assert.That(restored.RecoveryFilePath).IsNull();
        await Assert.That(restored.Rows[0].Title).IsEqualTo("recovered");
        File.Delete(path);
        File.Delete(book.RecoveryFilePath!);
    }

    /// <summary>Reads legacy values, absent properties, unknown properties and nullable titles.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task OriginalSchemaRoundTrips()
    {
        const string Json = """
            [
              {
                "Id":"a32abbde-0901-4588-a7c5-58c850f679c7",
                "Title":"tea \"with\" milk ☕",
                "Kind":2,
                "IsCompleted":false,
                "IsPaused":true,
                "DueAt":"2030-12-31T15:00:00+02:00",
                "Duration":"1.01:02:03.1234567",
                "PausedRemaining":"00:20:00",
                "FutureMetadata":{"nested":[1,2,3]}
              },
              {"Title":null},
              {}
            ]
            """;
        var path = Path.Combine(Path.GetTempPath(), $"veylorarx-plans-{Guid.NewGuid()}.json");
        await File.WriteAllTextAsync(path, Json);
        var book = new PlanBook(path, new TestClock());
        const int ExpectedRows = 3;
        const int RemainingMinutes = 20;
        await Assert.That(book.Rows.Count).IsEqualTo(ExpectedRows);
        await Assert.That(book.Rows[0].Id).IsEqualTo(Guid.Parse("a32abbde-0901-4588-a7c5-58c850f679c7"));
        await Assert.That(book.Rows[0].Remaining).IsEqualTo(TimeSpan.FromMinutes(RemainingMinutes));
        await Assert.That(book.Rows[1].Title).IsEqualTo(string.Empty);
        await Assert.That(book.Rows[2].Kind).IsEqualTo(PlanKind.Todo);
        book.Complete(book.Rows[1].Id);
        var saved = await File.ReadAllBytesAsync(path);
        using var document = JsonDocument.Parse(saved);
        await Assert.That(document.RootElement[0].GetProperty("Duration").GetString()).IsEqualTo("1.01:02:03.1234567");
        await Assert.That(document.RootElement[0].GetProperty("PausedRemaining").GetString()).IsEqualTo("00:20:00");
        var restored = new PlanBook(path, new TestClock());
        await Assert.That(restored.Rows[0]).IsEqualTo(book.Rows[0]);
        await Assert.That(restored.Rows[1].IsCompleted).IsTrue();
        File.Delete(path);
    }

    /// <summary>Reuses static snapshots while advancing running countdowns.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task SnapshotsAreCachedUntilTheyChange()
    {
        var path = Path.Combine(Path.GetTempPath(), $"veylorarx-plans-{Guid.NewGuid()}.json");
        var clock = new TestClock();
        var book = new PlanBook(path, clock);
        await Assert.That(book.Execute("+ task")).IsTrue();
        var tasks = book.Rows;
        clock.Advance(TimeSpan.FromSeconds(1));
        await Assert.That(ReferenceEquals(tasks, book.Rows)).IsTrue();
        await Assert.That(book.Execute("timer 1 tea")).IsTrue();
        var running = book.Rows;
        await Assert.That(ReferenceEquals(running, book.Rows)).IsTrue();
        clock.Advance(TimeSpan.FromSeconds(1));
        await Assert.That(ReferenceEquals(running, book.Rows)).IsFalse();
        const int RemainingSeconds = 59;
        await Assert.That(book.Rows[1].Remaining).IsEqualTo(TimeSpan.FromSeconds(RemainingSeconds));
        book.Pause(book.Rows[1].Id);
        var paused = book.Rows;
        clock.Advance(TimeSpan.FromSeconds(1));
        await Assert.That(ReferenceEquals(paused, book.Rows)).IsTrue();
        book.Complete(book.Rows[1].Id);
        var completed = book.Rows;
        clock.Advance(TimeSpan.FromSeconds(1));
        await Assert.That(ReferenceEquals(completed, book.Rows)).IsTrue();
        File.Delete(path);
    }

    /// <summary>Asserts a blocked save preserves the snapshot and storage.</summary>
    /// <param name="book">The book to edit.</param>
    /// <param name="path">The storage path.</param>
    /// <param name="edit">The attempted edit.</param>
    /// <returns>The asynchronous assertion.</returns>
    private static async Task CheckBlocked(PlanBook book, string path, Action edit)
    {
        var before = book.Rows;
        var original = await File.ReadAllTextAsync(path);
        UnauthorizedAccessException? failure = null;
        await using (var held = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            try
            {
                edit();
            }
            catch (UnauthorizedAccessException exception)
            {
                failure = exception;
            }
        }

        await Assert.That(failure).IsNotNull();
        await Assert.That(ReferenceEquals(before, book.Rows)).IsTrue();
        await Assert.That(await File.ReadAllTextAsync(path)).IsEqualTo(original);
        await Assert.That(Directory.GetFiles(Path.GetDirectoryName(path)!, "*.tmp").Length).IsEqualTo(0);
        book.Delete(Guid.NewGuid());
        await Assert.That(book.Rows.Count).IsEqualTo(before.Count);
        for (var index = 0; index < before.Count; index++)
        {
            await Assert.That(book.Rows[index]).IsEqualTo(before[index]);
        }

        await Assert.That(await File.ReadAllTextAsync(path)).IsEqualTo(original);
    }
}
