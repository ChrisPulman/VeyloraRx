// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using VeyloraRx.Calculation;
using VeyloraRx.Clipboard;
using VeyloraRx.Controls;
using VeyloraRx.Core;
using VeyloraRx.Metrics;
using VeyloraRx.Plans;
using VeyloraRx.Search;
using VeyloraRx.Settings;
using VeyloraRx.Shelf;
using VeyloraRx.Windows;

namespace VeyloraRx;

/// <summary>Session data and projections shared by the dock, launcher and command client.</summary>
internal sealed partial class ShellModel : IDisposable
{
    /// <summary>Extends an indexed launcher search on demand.</summary>
    internal const string MoreFiles = "more-files";

    /// <summary>Number of file matches revealed per request.</summary>
    internal const int FileBatch = 60;

    /// <summary>Verb for monitor-local window arrangements.</summary>
    internal const string ArrangeVerb = "arrange";

    /// <summary>Rebuilds the shared drive inventory independently of the launcher index.</summary>
    internal const string RebuildVerb = "rebuild-drives";

    /// <summary>Controls local drive cache persistence.</summary>
    internal const string CacheVerb = "drive-cache";

    /// <summary>Marks the active item in a preference group.</summary>
    private const string SelectedSuffix = "    ✓";

    /// <summary>Defines the launch action.</summary>
    private const string LaunchAction = "launch";

    /// <summary>Defines the control action.</summary>
    private const string ControlAction = "control";

    /// <summary>Defines the maximum results.</summary>
    private const int MaximumResults = FileBatch;

    /// <summary>Shared search cache action for Settings and the command list.</summary>
    private static readonly Tile RebuildDrives = new("Rebuild drive cache", RebuildVerb, string.Empty);

    /// <summary>One-shot commands are distinct from persistent density preferences.</summary>
    private static readonly Tile[] Arrangements =
    [
        new("Tile windows in a grid", ArrangeVerb, "Grid"),
        new("Arrange windows in columns", ArrangeVerb, "Columns"),
        new("Stack windows in rows", ArrangeVerb, "Rows"),
        new("Undo last arrangement", ArrangeVerb, "Undo"),
    ];

    /// <summary>Power and repair destinations in display order, independent of catalogue size.</summary>
    private static readonly string[] PowerIds =
    [
        "powersleep", "panel-power-options", "energyrecommendations", "batterysaver", "batterysaver-usagedetails",
        "windowsupdate", "windowsupdate-restartoptions", "windowsdefender", "recovery", "appsfeatures", "about", "power-menu",
    ];

    /// <summary>Tracks the pages.</summary>
    private static readonly Tile[] Pages =
    [
        new("Show Windows controls", "reveal", string.Empty),
        new("VeyloraRx File Explorer", ShortcutGuide.BrowserVerb, string.Empty),
        new("Windows shortcuts and settings", "open", "Access"),
        new("Switch windows", "open", "Windows"),
        new("Control centre", "open", "Controls"),
        new("Settings and themes", "open", "Settings"),
        new("Appearance and themes", "prefix", "#"),
        new("Pinned apps", "open", "Pins"),
        new("Clipboard history", "open", "Clipboard"),
        new("File shelf", "open", "Shelf"),
        new("Tasks, timers and appointments", "open", "Plans"),
        new("Calendar", "open", "Calendar"),
        new("Notifications", "open", "Notifications"),
        new("Performance and battery", "open", "Performance"),
        new("Power and system tools", "open", "Power"),
        new("Window layouts and displays", "open", "Layouts"),
        new("Task View and desktops", "workspace", "overview"),
        new("New virtual desktop", "workspace", "new"),
        new("Previous desktop", "workspace", "previous"),
        new("Next desktop", "workspace", "next"),
        new("Show desktop", "desktop", string.Empty),
        new("Compact Files panel", "open", "Files"),
        new("Search connected drives", "prefix", "/"),
        new("Windows File Explorer", "explorer", string.Empty),
        RebuildDrives,
        new("Refresh apps and files", "rescan", string.Empty),
        new("Search help", "open", "Help"),
        new("Quit VeyloraRx", "quit", string.Empty),
    ];

    /// <summary>Tracks the help.</summary>
    private static readonly Tile[] Help =
    [
        new(">    Commands", "prefix", ">"),
        new("@    Open windows", "prefix", "@"),
        new("/    Files", "prefix", "/"),
        new(",    Windows settings", "prefix", ","),
        new("=    Calculate and copy", "prefix", "="),
        new("#    Themes", "prefix", "#"),
        new(";    Clipboard", "prefix", ";"),
        new("+    Add a task or appointment    ·    optional tz:UTC", "prefix", "+ "),
        new("+    Repeat a task daily, weekly or monthly", "prefix", "+ "),
        new("+    All-day event    ·    title YYYY-MM-DD all-day", "prefix", "+ "),
        new("Timer    Start a countdown in minutes", "prefix", "timer "),
    ];

    /// <summary>Tracks the store.</summary>
    private readonly SettingsStore _store;

    /// <summary>Initializes a new instance of the <see cref="ShellModel"/> class.</summary>
    /// <param name="settingsDirectory">The settings directory.</param>
    /// <param name="dataDirectory">The data directory.</param>
    internal ShellModel(string settingsDirectory, string dataDirectory)
    {
        _store = new(Path.Combine(settingsDirectory, "settings.json"));
        var startup = _store.LoadForStartup();
        Settings = startup.Settings;
        if (startup.Recovery != SettingsRecovery.None)
        {
            AddAlert($"Settings recovery used {startup.Recovery}. Takeover is off. Your original file was preserved.");
        }

        Shelf = new(Path.Combine(dataDirectory, "shelf.txt"));
        if (Shelf.HasInvalidStorage)
        {
            AddAlert("The file shelf could not be read. VeyloraRx preserved the original and paused changes.");
        }

        Plans = new(Path.Combine(dataDirectory, "plans.json"));
        if (Plans.RecoveryFilePath is not null)
        {
            AddAlert("VeyloraRx preserved your unreadable plans file in its data directory.");
        }
    }

    /// <summary>Gets the state.</summary>
    internal ShellState State { get; } = new();

    /// <summary>Gets or sets whether Control centre is observing the default capture endpoint.</summary>
    internal bool InputSelected { get; set; }

    /// <summary>Gets or sets the observed default audio endpoint on the UI thread.</summary>
    internal OutputReading Output { get; set; }

    /// <summary>Gets the rows.</summary>
    internal List<Tile> Rows { get; } = [with(capacity: MaximumResults)];

    /// <summary>Gets the shelf.</summary>
    internal FileShelf Shelf { get; }

    /// <summary>Gets the plans.</summary>
    internal PlanBook Plans { get; }

    /// <summary>Gets the history.</summary>
    internal ClipboardHistory History { get; } = new();

    /// <summary>Gets the recent system readings for the performance panel.</summary>
    internal SystemSampleHistory Samples { get; } = new();

    /// <summary>Gets or sets the application used to narrow window switching.</summary>
    internal WindowItem? ApplicationFilter { get; set; }

    /// <summary>Gets the settings.</summary>
    internal UserSettings Settings { get; private set; }

    /// <summary>Gets the alerts.</summary>
    internal List<string> Alerts { get; } = [];

    /// <summary>Gets or sets the index.</summary>
    internal SearchIndex? Index { get; set; }

    /// <summary>Gets or sets progress of on-demand connected drive indexing.</summary>
    internal string? DriveStatus { get; set; }

    /// <summary>Gets or sets the visible file budget for the current query.</summary>
    internal int VisibleFiles { get; set; } = FileBatch;

    /// <summary>Gets or sets the asynchronous ranking adapter used by the desktop.</summary>
    internal Func<string, bool, IReadOnlyList<SearchResult>>? Rank { get; set; }

    /// <summary>Gets or sets the windows.</summary>
    internal IReadOnlyList<WindowItem> Windows { get; set; } = [];

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => State.Dispose();

    /// <summary>Commits validated preferences and applies privacy changes.</summary>
    /// <param name="settings">The settings.</param>
    /// <param name="interactive">Whether to offer local resolution when the file changed on disk.</param>
    internal void Save(UserSettings settings, bool interactive = false)
    {
        try
        {
            _store.Save(settings);
        }
        catch (SettingsConflictException) when (interactive)
        {
            _pendingSettings = settings;
            throw;
        }

        _pendingSettings = null;
        ApplySettings(_store.Current);
    }

    /// <summary>Reads updated preferences and clears disabled history.</summary>
    internal void Reload()
    {
        ApplySettings(_store.Reload());
        _pendingSettings = null;
    }

    /// <summary>Adds or removes a launcher target from the pin list.</summary>
    /// <param name="target">The target.</param>
    internal void TogglePin(string target)
    {
        var pins = new List<string>(Settings.Pins);
        var index = pins.FindIndex(item => item.Equals(target, StringComparison.OrdinalIgnoreCase));
        if (index >= 0)
        {
            pins.RemoveAt(index);
        }
        else
        {
            pins.Add(target);
        }

        Save(Settings with { Pins = [.. pins] }, true);
    }

    /// <summary>Rebuilds the visible results for the current page and query.</summary>
    internal void Project()
    {
        Rows.Clear();
        var query = State.Query.Trim();
        switch (State.Page)
        {
            case ShellPage.Search:
            {
                Search(query);
                break;
            }

            case ShellPage.Windows:
            {
                AddWindows(query);
                break;
            }

            case ShellPage.Snap:
            {
                AddZones(query);
                break;
            }

            case ShellPage.Access:
            {
                Access(query);
                break;
            }

            case ShellPage.Performance:
            {
                Performance(query);
                break;
            }

            case ShellPage.Controls:
            {
                AddAudio(query);
                AddControls(query);
                break;
            }

            case ShellPage.Settings:
            {
                Preferences(query);
                break;
            }

            case ShellPage.Clipboard:
            {
                AddHistory(query);
                break;
            }

            default:
            {
                ProjectTools(query);
                break;
            }
        }
    }

    /// <summary>Keeps the most recent session messages in bounded storage.</summary>
    /// <param name="message">The message.</param>
    internal void AddAlert(string message)
    {
        const int Limit = 32;
        if (Alerts.Count == Limit)
        {
            Alerts.RemoveAt(0);
        }

        Alerts.Add(message);
    }

    /// <summary>Recognizes bare filename patterns while preserving calculator expressions and help searches.</summary>
    /// <param name="mode">Explicit launcher mode.</param>
    /// <param name="query">Trimmed input.</param>
    /// <returns>Whether to search drives without stripping the first character.</returns>
    private static bool IsFilePattern(LauncherMode mode, string query) => mode switch
    {
        LauncherMode.Applications => query.AsSpan().ContainsAny('*', '?') && !Calculator.TryEvaluate(query, out _),
        LauncherMode.Help => query.AsSpan().ContainsAny('.', '*'),
        _ => false,
    };

    /// <summary>Builds the rows for the selected utility.</summary>
    /// <param name="query">The query.</param>
    private void ProjectTools(string query)
    {
        switch (State.Page)
        {
            case ShellPage.Plans or ShellPage.Calendar:
            {
                AddPlans(query);
                break;
            }

            case ShellPage.Pins:
            {
                AddPaths(Settings.Pins, query, LaunchAction);
                break;
            }

            case ShellPage.Shelf:
            {
                AddPaths(Shelf.Items, query, "shelf");
                break;
            }

            case ShellPage.Layouts:
            {
                AddItems(Arrangements, query);
                AddLayouts(query);
                break;
            }

            case ShellPage.Power:
            {
                AddPower(query);
                break;
            }

            case ShellPage.Notifications:
            {
                Rows.Add(new("Windows notifications and calendar", NativeVerb, "notification-center"));
                for (var i = Alerts.Count - 1; i >= 0; i--)
                {
                    Add(new(Alerts[i], "dismiss", i.ToString(CultureInfo.InvariantCulture)), query);
                }

                break;
            }

            case ShellPage.Help:
            {
                AddHelp(query);
                break;
            }

            default:
            {
                return;
            }
        }
    }

    /// <summary>Projects prefix and key help without allocating a substring per keystroke.</summary>
    /// <param name="filter">Text following the question mark or entered in the Help panel.</param>
    private void AddHelp(ReadOnlySpan<char> filter)
    {
        AddItems(Help, filter);
        AddItems(ShortcutGuide.Rows, filter);
    }

    /// <summary>Selects a launcher provider by prefix.</summary>
    /// <param name="query">The query.</param>
    private void Search(string query)
    {
        var mode = LauncherPrefix.Classify(query);
        if (IsFilePattern(mode, query))
        {
            AddResults(query, true);
            return;
        }

        if (mode == LauncherMode.Help)
        {
            AddHelp(query.AsSpan(1).Trim());
            return;
        }

        var term = mode == LauncherMode.Applications ? query : query[1..].Trim();
        switch (mode)
        {
            case LauncherMode.Applications:
            {
                Unified(term);
                break;
            }

            case LauncherMode.Commands:
            {
                AddItems(Pages, term);
                break;
            }

            case LauncherMode.Add:
            {
                AddPlans(query);
                break;
            }

            case LauncherMode.Calculation:
            {
                Calculate(term);
                break;
            }

            default:
            {
                Narrow(mode, term);
                break;
            }
        }
    }

    /// <summary>Runs a single provider for a prefixed query.</summary>
    /// <param name="mode">The mode.</param>
    /// <param name="term">The term.</param>
    private void Narrow(LauncherMode mode, string term)
    {
        if (mode == LauncherMode.Themes)
        {
            AddThemes(term);
        }
        else if (mode == LauncherMode.Windows)
        {
            AddWindows(term);
        }
        else if (mode == LauncherMode.Files)
        {
            AddResults(term, true);
        }
        else if (mode == LauncherMode.Clipboard)
        {
            AddHistory(term);
        }
        else
        {
            AddControls(term);
        }
    }

    /// <summary>Combines shell actions, calculations and indexed results.</summary>
    /// <param name="query">The query.</param>
    private void Unified(string query)
    {
        if (query.Length == 0)
        {
            AddPaths(Settings.Pins, query, LaunchAction);
            AddItems(Pages, query);
        }
        else
        {
            if (query.StartsWith("timer ", StringComparison.OrdinalIgnoreCase))
            {
                Rows.Add(new($"Start  ·  {query}", "plan", query));
            }

            Calculate(query);
            AddItems(Pages, query);
        }

        AddResults(query, false);
        if (query.Length > 0)
        {
            AddControls(query);
        }
    }

    /// <summary>Offers a copy action for a valid expression.</summary>
    /// <param name="term">The term.</param>
    private void Calculate(string term)
    {
        if (!Calculator.TryEvaluate(term, out var answer))
        {
            return;
        }

        var value = answer.ToString("G15", CultureInfo.InvariantCulture);
        Rows.Add(new($"Copy result    {value}", "copy", value));
    }

    /// <summary>Adds Results.</summary>
    /// <param name="query">The query.</param>
    /// <param name="filesOnly">The files only.</param>
    private void AddResults(string query, bool filesOnly)
    {
        if (Index is null && (!filesOnly || Rank is null))
        {
            Rows.Add(new("Indexing apps and files…", "none", string.Empty));
            return;
        }

        var results = Rank?.Invoke(query, filesOnly) ?? Index!.Search(query, MaximumResults, filesOnly, CancellationToken.None);
        AddRankedRows(results, query, filesOnly);
        if (filesOnly && DriveStatus is not null)
        {
            Rows.Add(new(DriveStatus, "open", "Files"));
        }
    }

    /// <summary>Uses the extra match as evidence that more results are available.</summary>
    /// <param name="results">Worker snapshot.</param>
    /// <param name="query">File search expression.</param>
    /// <param name="filesOnly">Whether to show paths and continuation.</param>
    private void AddRankedRows(IReadOnlyList<SearchResult> results, string query, bool filesOnly)
    {
        foreach (var result in results)
        {
            if (filesOnly && Rows.Count == VisibleFiles)
            {
                Rows.Add(new("Show more files", MoreFiles, query));
                break;
            }

            Rows.Add(new(result.Title, LaunchAction, result.Target) { Metadata = filesOnly ? result.Target : null });
        }
    }

    /// <summary>Adds Windows.</summary>
    /// <param name="query">The query.</param>
    private void AddWindows(string query)
    {
        foreach (var window in Windows)
        {
            if (ApplicationFilter is null || WindowCatalog.SameApplication(ApplicationFilter, window))
            {
                Add(new(window.Title, "window", window.Handle.ToString(CultureInfo.InvariantCulture)) { Window = window }, query);
            }
        }
    }

    /// <summary>Previews one exact control or searches all Windows access actions.</summary>
    /// <param name="query">Trimmed access panel filter.</param>
    private void Access(string query)
    {
        if (query.StartsWith(SystemControls.PreviewPrefix, StringComparison.Ordinal))
        {
            if (SystemControls.FindById(query.AsSpan(SystemControls.PreviewPrefix.Length)) is { } item)
            {
                AddControl(item);
            }

            return;
        }

        Add(Pages[0], query);
        AddControls(query);
    }

    /// <summary>Offers the other device without subscribing until the user selects it.</summary>
    /// <param name="query">Control centre filter.</param>
    private void AddAudio(string query)
    {
        var playback = "Output controls speakers output volume up volume down mute unmute output louder quieter audio".Contains(query, StringComparison.OrdinalIgnoreCase);
        const string CaptureTerms = "Input microphone controls microphone level microphone volume up microphone volume down mute microphone unmute microphone louder quieter audio";
        var capture = CaptureTerms.Contains(query, StringComparison.OrdinalIgnoreCase);
        if (InputSelected ? capture : playback)
        {
            Rows.Add(Output.Row(OutputReading.Toggle, InputSelected));
            Rows.Add(Output.Row(OutputReading.Down, InputSelected));
            Rows.Add(Output.Row(OutputReading.Up, InputSelected));
        }

        if (capture || playback)
        {
            Rows.Add(Output.Row(OutputReading.Switch, InputSelected));
        }
    }

    /// <summary>Adds Controls.</summary>
    /// <param name="query">The query.</param>
    private void AddControls(string query)
    {
        var controls = SystemControls.Items;
        for (var index = 0; index < controls.Count; index++)
        {
            var item = controls[index];
            if (SystemControls.Matches(item, query))
            {
                AddControl(item);
            }
        }
    }

    /// <summary>Lists editable shell settings.</summary>
    /// <param name="query">The query.</param>
    private void Preferences(string query)
    {
        if (_pendingSettings is not null)
        {
            AddItems(ConflictChoices, query);
            return;
        }

        Add(new(Settings.Takeover ? "Start in takeover mode    On" : "Start in takeover mode    Off", "takeover", string.Empty), query);
        Add(new(Settings.ShowClock ? "Show clock    On" : "Show clock    Off", "clock", string.Empty), query);
        Add(new("Appearance and themes", "prefix", "#"), query);
        Add(new(Settings.WindowsLeftAligned ? "Windows taskbar alignment    Left" : "Windows taskbar alignment    Centred", "windows-alignment", string.Empty), query);
        var searchLabel = Settings.WindowsSearch switch
        {
            "Label" => "Windows taskbar search    Icon and label",
            "Icon" => "Windows taskbar search    Icon only",
            "Hidden" => "Windows taskbar search    Hidden",
            _ => "Windows taskbar search    Search box",
        };
        Add(new(searchLabel, "windows-search", string.Empty), query);
        Add(new(Settings.ClipboardHistory ? "Clipboard history    On" : "Clipboard history    Off", "history", string.Empty), query);
        Add(new($"Dock position    {Settings.DockEdge}", "edge", string.Empty), query);
        Add(new(Settings.DockAutoHide ? "Auto-hide dock    On" : "Auto-hide dock    Off", "autohide", string.Empty), query);
        Add(new(Settings.DockReserve ? "Reserve dock space when visible    On" : "Reserve dock space when visible    Off", "reserve", string.Empty), query);
        Add(new(Settings.PersistDriveCache ? "Save drive cache on disk    On" : "Save drive cache on disk    Off", CacheVerb, string.Empty), query);
        Add(RebuildDrives with { Metadata = DriveStatus }, query);
        Add(new("Reload settings from disk", "reload", string.Empty), query);
        AddLayouts(query);
        AddThemes(query);
    }

    /// <summary>Adds Layouts.</summary>
    /// <param name="query">The query.</param>
    private void AddLayouts(string query)
    {
        ReadOnlySpan<string> sizes = ["Compact", "Balanced", "Spacious"];
        ReadOnlySpan<string> policies = ["All", "Primary", "Active"];
        foreach (var size in sizes)
        {
            var mark = Settings.Layout == size ? SelectedSuffix : string.Empty;
            Add(new($"Layout    {size}{mark}", "layout", size), query);
        }

        foreach (var policy in policies)
        {
            var mark = Settings.Displays == policy ? SelectedSuffix : string.Empty;
            Add(new($"Displays    {policy}{mark}", "screens", policy), query);
        }
    }

    /// <summary>Adds Themes.</summary>
    /// <param name="query">The query.</param>
    private void AddThemes(string query)
    {
        foreach (var theme in Appearance.Choices)
        {
            var item = theme.Choice.Target == Settings.Theme ? theme.Applied : theme.Choice;
            if (item.Title.Contains(query, StringComparison.OrdinalIgnoreCase) || item.Target.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                Rows.Add(item);
            }
        }
    }

    /// <summary>Adds History.</summary>
    /// <param name="query">The query.</param>
    private void AddHistory(string query)
    {
        if (!Settings.ClipboardHistory)
        {
            Rows.Add(new("Enable text history for this session and future launches", "history", string.Empty));
            return;
        }

        foreach (var entry in History.Search(query))
        {
            Rows.Add(new(entry.Text, "copy", entry.Text));
        }
    }

    /// <summary>Adds Paths.</summary>
    /// <param name="values">The values.</param>
    /// <param name="query">The query.</param>
    /// <param name="verb">The verb.</param>
    private void AddPaths(IReadOnlyList<string> values, string query, string verb)
    {
        foreach (var path in values)
        {
            Add(new(InstalledApplications.Caption(path), verb, path), query);
        }
    }

    /// <summary>Adds Power.</summary>
    /// <param name="query">The query.</param>
    private void AddPower(string query)
    {
        Add(Pages[0], query);
        foreach (var id in PowerIds)
        {
            var item = SystemControls.FindById(id)!;
            if (item.Title.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                AddControl(item);
            }
        }

        Add(Pages[^1], query);
    }

    /// <summary>Adds Plans.</summary>
    /// <param name="query">The query.</param>
    private void AddPlans(string query)
    {
        if (query.StartsWith('+'))
        {
            AddDraft(query);
            return;
        }

        if (query.StartsWith("timer ", StringComparison.OrdinalIgnoreCase))
        {
            Rows.Add(new($"Add    {query}", "plan", query));
            return;
        }

        if (State.Page == ShellPage.Calendar && AddCalendar(query))
        {
            return;
        }

        foreach (var entry in Plans.Rows)
        {
            var label = entry.IsCompleted ? "✓  " : "○  ";
            var time = entry.Kind == PlanKind.Timer ? entry.Countdown : entry.DisplaySchedule;
            Add(new($"{label}{entry.Title}    {time}", "task", entry.Id.ToString("D")), query);
        }
    }

    /// <summary>Adds Items.</summary>
    /// <param name="items">The items.</param>
    /// <param name="query">The query.</param>
    private void AddItems(ReadOnlySpan<Tile> items, ReadOnlySpan<char> query)
    {
        foreach (ref readonly var item in items)
        {
            Add(item, query);
        }
    }

    /// <summary>Appends matching rows using ordinal case-insensitive search.</summary>
    /// <param name="item">The item.</param>
    /// <param name="query">The query.</param>
    private void Add(in Tile item, ReadOnlySpan<char> query)
    {
        if (item.Title.AsSpan().Contains(query, StringComparison.OrdinalIgnoreCase))
        {
            Rows.Add(item);
        }
    }
}
