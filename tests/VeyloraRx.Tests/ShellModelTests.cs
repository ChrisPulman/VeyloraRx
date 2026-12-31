// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Core;
using VeyloraRx.Search;

namespace VeyloraRx.Tests;

/// <summary>Exercises managed host projections without opening native windows.</summary>
public sealed partial class ShellModelTests
{
    /// <summary>Case-insensitive search input.</summary>
    private const string Filter = "example";

    /// <summary>Typed application launch verb.</summary>
    private const string LaunchAction = "launch";

    /// <summary>Projects every navigation surface and its filtering behavior.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task Surfaces()
    {
        using var fixture = new Fixture();
        var model = fixture.Model;
        const int Handle = 42;
        model.Windows = [new(Handle, 1, "Example window", "app", "app.exe", false, false)];
        model.SnapTarget = model.Windows[0];
        model.TogglePin(@"C:\Apps\Example.exe");
        _ = model.Shelf.Add(@"C:\Files\Example.txt");
        foreach (var page in Enum.GetValues<ShellPage>())
        {
            model.State.Open(page);
            model.Project();

            // The virtual Files list reads FolderView directly and leaves the launcher projection empty.
            await Assert.That(model.Rows.Count > 0).IsEqualTo(page is not (ShellPage.Closed or ShellPage.Plans or ShellPage.Files));
            model.State.SetQuery("no-match-7d1b0");
            model.Project();
            await Assert.That(model.Rows.Count).IsEqualTo(page is ShellPage.Search or ShellPage.Clipboard or ShellPage.Notifications or ShellPage.Calendar ? 1 : 0);
        }

        Project(model, ShellPage.Windows, "EXAMPLE");
        await Assert.That(model.Rows.Count).IsEqualTo(1);
        await Assert.That(model.Rows[0]).IsEqualTo(new("Example window", "window", "42") { Window = model.Windows[0] });
        Project(model, ShellPage.Pins, Filter);
        await Assert.That(model.Rows.Count).IsEqualTo(1);
        await Assert.That(model.Rows[0].Verb).IsEqualTo(LaunchAction);
        Project(model, ShellPage.Shelf, Filter);
        await Assert.That(model.Rows.Count).IsEqualTo(1);
        await Assert.That(model.Rows[0].Verb).IsEqualTo("shelf");
    }

    /// <summary>Persists settings, toggles pins case insensitively and clears disabled history.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task SettingsAndHistory()
    {
        using var fixture = new Fixture();
        var model = fixture.Model;
        model.TogglePin(@"C:\Example.exe");
        model.TogglePin(@"c:\EXAMPLE.exe");
        await Assert.That(model.Settings.Pins.Length).IsEqualTo(0);
        model.Save(model.Settings with { ClipboardHistory = true, Takeover = false, ShowClock = false, Theme = "Dark" });
        const string Clip = "Example clipboard";
        model.History.SetSessionMonitoring(true);
        _ = model.History.Add(Clip);
        Project(model, ShellPage.Clipboard, Filter);
        await Assert.That(model.Rows.Count).IsEqualTo(1);
        await Assert.That(model.Rows[0]).IsEqualTo(new(Clip, "copy", Clip));
        Project(model, ShellPage.Search, "; example");
        await Assert.That(model.Rows.Count).IsEqualTo(1);
        Project(model, ShellPage.Settings, string.Empty);
        await Assert.That(model.Rows.Exists(static row => row.Title == "Show clock    Off")).IsTrue();
        await Assert.That(model.Rows.Exists(static row => row.Title == "Start in takeover mode    Off")).IsTrue();
        model.Save(model.Settings with { ClipboardHistory = false });
        await Assert.That(model.History.Items.Count).IsEqualTo(0);
        model.Reload();
        await Assert.That(model.Settings.ShowClock).IsFalse();
    }

    /// <summary>Routes launcher prefixes and mixed searches into typed rows.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task Launcher()
    {
        using var fixture = new Fixture();
        var model = fixture.Model;
        foreach (var query in new[] { string.Empty, ">", "? ignored", "+ task", "= 2+3", "=invalid", "#", "@", "/", ";", ",", "timer 1 break", "2+3" })
        {
            Project(model, ShellPage.Search, query);
            await Assert.That(model.Rows.TrueForAll(static row => row.Title is not null)).IsTrue();
        }

        Project(model, ShellPage.Search, "= 2+3");
        await Assert.That(model.Rows.Count).IsEqualTo(1);
        await Assert.That(model.Rows[0]).IsEqualTo(new("Copy result    5", "copy", "5"));
        Project(model, ShellPage.Search, "> quit");
        await Assert.That(model.Rows.Count).IsEqualTo(1);
        await Assert.That(model.Rows[0].Verb).IsEqualTo("quit");
        model.Index = SearchIndex.Build(new SearchIndexOptions
        {
            ApplicationRoots = [],
            FileRoots = [],
            AdditionalApplications = [new("Example application", "example.exe", SearchResultKind.Application)],
        });
        Project(model, ShellPage.Search, "Example");
        await Assert.That(model.Rows.Exists(static row => row.Target == "example.exe" && row.Verb == LaunchAction)).IsTrue();
        Project(model, ShellPage.Search, "/ Example");
        await Assert.That(model.Rows.Count).IsEqualTo(0);
    }

    /// <summary>Projects completed tasks, undated tasks, appointments, timers and bounded alerts.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task PlansAndAlerts()
    {
        using var fixture = new Fixture();
        var model = fixture.Model;
        const int PlanCount = 3;
        const int AlertCapacity = 32;
        _ = model.Plans.Execute("+ Example task");
        _ = model.Plans.Execute("+ Example appointment 2030-01-01 12:00");
        _ = model.Plans.Execute("timer 1 Example timer");
        model.Plans.Complete(model.Plans.Rows[0].Id);
        Project(model, ShellPage.Plans, "Example");
        await Assert.That(model.Rows.Count).IsEqualTo(PlanCount);
        await Assert.That(model.Rows[0].Title.StartsWith('✓')).IsTrue();
        Project(model, ShellPage.Plans, "+ Example");
        const int DraftChoices = 2;
        await Assert.That(model.Rows.Count).IsEqualTo(DraftChoices);
        await Assert.That(model.Rows[0].Verb).IsEqualTo("plan");
        Project(model, ShellPage.Calendar, "timer 2 Example");
        await Assert.That(model.Rows.Count).IsEqualTo(1);
        await Assert.That(model.Rows[0].Target).IsEqualTo("timer 2 Example");
        for (var index = 0; index <= AlertCapacity; index++)
        {
            model.AddAlert($"Alert {index}");
        }

        await Assert.That(model.Alerts.Count).IsEqualTo(AlertCapacity);
        await Assert.That(model.Alerts[0]).IsEqualTo("Alert 1");
        Project(model, ShellPage.Notifications, "Alert");
        await Assert.That(model.Rows[1]).IsEqualTo(new("Alert 32", "dismiss", "31"));
    }

    /// <summary>Each selected density and display policy marks exactly its own settings row.</summary>
    /// <param name="layout">Density preset.</param>
    /// <param name="displays">Display policy.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments("Compact", "All")]
    [Arguments("Balanced", "Primary")]
    [Arguments("Spacious", "Active")]
    public async Task LayoutSettings(string layout, string displays)
    {
        using var fixture = new Fixture();
        var model = fixture.Model;
        model.Save(model.Settings with { Layout = layout, Displays = displays });
        Project(model, ShellPage.Settings, "Layout");
        const int ChoiceCount = 3;
        await Assert.That(model.Rows.Count).IsEqualTo(ChoiceCount);
        await Assert.That(model.Rows.FindAll(static row => row.Title.EndsWith('✓')).Count).IsEqualTo(1);
        await Assert.That(model.Rows.Find(static row => row.Title.EndsWith('✓')).Target).IsEqualTo(layout);
        await Assert.That(model.Rows.TrueForAll(static row => row.Verb == "layout")).IsTrue();
        Project(model, ShellPage.Settings, "Displays");
        await Assert.That(model.Rows.Count).IsEqualTo(ChoiceCount);
        await Assert.That(model.Rows.FindAll(static row => row.Title.EndsWith('✓')).Count).IsEqualTo(1);
        await Assert.That(model.Rows.Find(static row => row.Title.EndsWith('✓')).Target).IsEqualTo(displays);
        await Assert.That(model.Rows.TrueForAll(static row => row.Verb == "screens")).IsTrue();
    }

    /// <summary>Desktop management commands remain typed projections until the user invokes one.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task DesktopCommandRows()
    {
        using var fixture = new Fixture();
        var model = fixture.Model;
        Project(model, ShellPage.Search, "> desktop");
        var workspaces = model.Rows.FindAll(static row => row.Verb == "workspace");
        await Assert.That(string.Join('|', workspaces.ConvertAll(static row => row.Target))).IsEqualTo("overview|new|previous|next");
        await Assert.That(model.Rows.Exists(static row => row.Verb == "desktop")).IsTrue();
    }

    /// <summary>Uses supplied worker rankings for normalized file and mixed queries.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task WorkerRankingProjection()
    {
        using var fixture = new Fixture();
        var model = fixture.Model;
        model.Index = SearchIndex.Build(new SearchIndexOptions { ApplicationRoots = [], FileRoots = [] });
        const string Query = "Report";
        const string ReportFile = "report.txt";
        var requests = new List<(string Query, bool Files)>();
        model.Rank = (query, files) =>
        {
            requests.Add((query, files));
            return [new("Ranked report", ReportFile, SearchResultKind.File)];
        };
        Project(model, ShellPage.Search, "/   Report  ");
        await Assert.That(model.Rows[0]).IsEqualTo(new("Ranked report", LaunchAction, ReportFile) { Metadata = ReportFile });
        Project(model, ShellPage.Search, Query);
        await Assert.That(model.Rows[0].Metadata).IsNull();
        await Assert.That(requests[0]).IsEqualTo((Query, true));
        await Assert.That(requests[1]).IsEqualTo((Query, false));
    }

    /// <summary>Builds rows for one query.</summary>
    /// <param name="model">Fixture data.</param>
    /// <param name="page">Selected page.</param>
    /// <param name="query">Filter text.</param>
    private static void Project(ShellModel model, ShellPage page, string query)
    {
        model.State.Open(page);
        model.State.SetQuery(query);
        model.Project();
    }

    /// <summary>Owns test-only state under a random temporary directory.</summary>
    private sealed class Fixture : IDisposable
    {
        /// <summary>Isolated directory.</summary>
        private readonly string _root = Path.Combine(Path.GetTempPath(), $"VeyloraRx-tests-{Guid.NewGuid():N}");

        /// <summary>Initializes a new instance of the <see cref="Fixture"/> class.</summary>
        internal Fixture() => Model = new(Path.Combine(_root, "settings"), Path.Combine(_root, "data"));

        /// <summary>Gets the session under test.</summary>
        internal ShellModel Model { get; }

        /// <inheritdoc/>
        public void Dispose()
        {
            Model.Dispose();
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, true);
            }
        }
    }
}
