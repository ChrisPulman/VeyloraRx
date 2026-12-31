// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Core;

namespace VeyloraRx.Tests;

/// <summary>Verifies calendar navigation and appointment completion on the native list model.</summary>
public sealed partial class ShellModelTests
{
    /// <summary>Zone completion changes the input without creating an entry.</summary>
    /// <param name="page">The starting surface.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments(ShellPage.Calendar)]
    [Arguments(ShellPage.Search)]
    [Arguments(ShellPage.Plans)]
    public async Task PickInstalledZone(ShellPage page)
    {
        using var fixture = new Fixture();
        var model = fixture.Model;
        const string Draft = "+ team tomorrow 12:00 weekly";
        Project(model, page, Draft);
        var picker = model.Rows[1];
        await Assert.That(picker.Verb).IsEqualTo(ShellModel.EditPlanVerb);
        Project(model, page, ShellModel.PlanInput(Draft, picker));
        await Assert.That(model.Rows.Count).IsEqualTo(TimeZoneInfo.GetSystemTimeZones().Count + 1);
        await Assert.That(model.Rows[^1].Target).IsEqualTo(Draft);
        const string ZoneFilter = $"  {Draft} TZ:eastern stan";
        Project(model, page, ZoneFilter);
        var choice = model.Rows.Find(static item => item.Target == "Eastern Standard Time");
        await Assert.That(choice.Verb).IsEqualTo(ShellModel.ZoneVerb);
        var command = ShellModel.PlanInput(ZoneFilter, choice);
        await Assert.That(command).IsEqualTo($"{Draft} tz:Eastern Standard Time");
        Project(model, page, command);
        await Assert.That(model.Rows[0].Verb).IsEqualTo("plan");
        await Assert.That(model.Rows[0].Target).IsEqualTo(command);
        await Assert.That(model.Plans.Rows.Count).IsEqualTo(0);
        await Assert.That(model.Plans.Execute(command)).IsTrue();
        await Assert.That(model.Plans.Rows[0].ZoneId).IsEqualTo(choice.Target);
    }

    /// <summary>Never lets a picker action overrun the edit buffer.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task PickerLengthLimit()
    {
        using var fixture = new Fixture();
        var model = fixture.Model;
        var full = $"+{new string('a', Desktop.InputLength - 1)}";
        Project(model, ShellPage.Calendar, full);
        await Assert.That(model.Rows.Count).IsEqualTo(1);
        const string Suffix = " tz:";
        Project(model, ShellPage.Calendar, full[..^Suffix.Length] + Suffix);
        await Assert.That(model.Rows.Count).IsEqualTo(1);
        await Assert.That(model.Rows[0].Target).IsEqualTo(full[..^Suffix.Length]);
    }

    /// <summary>Calendar boundaries and leap years never generate impossible destinations.</summary>
    /// <param name="date">The date query.</param>
    /// <param name="target">The intended month destination.</param>
    /// <param name="count">The available actions.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments("0001-01-01", "0001-02-01", 5)]
    [Arguments("9999-12-31", "9999-11-30", 5)]
    [Arguments("2028-01-31", "2028-02-29", 7)]
    [Arguments("2029-03-31", "2029-02-28", 7)]
    public async Task CalendarLimits(string date, string target, int count)
    {
        using var fixture = new Fixture();
        var model = fixture.Model;
        Project(model, ShellPage.Calendar, date);
        await Assert.That(model.Rows.Count).IsEqualTo(count);
        await Assert.That(model.Rows[0].Target).IsEqualTo("dateandtime");
        await Assert.That(model.Rows[1].Title).Contains("No appointments");
        await Assert.That(model.Rows.Exists(item => item.Target == target)).IsTrue();
    }

    /// <summary>Agenda matches the displayed day and keeps native task identities.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task CalendarDayUsesDisplayedDate()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            await File.WriteAllTextAsync(Path.Combine(root.FullName, "plans.json"), """[{"Title":"Undated","Kind":1}]""");
            using var model = new ShellModel(root.FullName, root.FullName);
            const string Date = "2028-04-01";
            await Assert.That(model.Plans.Execute($"+ night {Date} 00:30 tz:Tokyo Standard Time")).IsTrue();
            await Assert.That(model.Plans.Execute($"+ holiday {Date} all-day")).IsTrue();
            await Assert.That(model.Plans.Execute("+ other 2028-04-02 08:00")).IsTrue();
            await Assert.That(model.Plans.Execute("timer 1 countdown")).IsTrue();
            var id = model.Plans.Rows[1].Id;
            model.Plans.Complete(id);
            Project(model, ShellPage.Calendar, Date);
            await Assert.That(model.Rows[1].Title).Contains("Completed");
            await Assert.That(model.Rows[1].Target).IsEqualTo(id.ToString("D"));
            await Assert.That(model.Rows[2].Title).Contains("Scheduled");
            await Assert.That(model.Rows[2].Title).Contains("all-day");
            await Assert.That(model.Rows[3].Target).IsEqualTo(string.Empty);
        }
        finally
        {
            root.Delete(true);
        }
    }
}
