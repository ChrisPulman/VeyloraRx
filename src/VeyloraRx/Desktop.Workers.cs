// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using VeyloraRx.Core;
using VeyloraRx.Ipc;
using VeyloraRx.Search;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx;

/// <summary>Serializes worker results and local command requests on the STA.</summary>
internal sealed partial class Desktop
{
    /// <summary>Defines the batch size.</summary>
    private const int BatchSize = 16;

    /// <summary>Defines the error status.</summary>
    private const string ErrorStatus = "error";

    /// <summary>Indicates that Explorer or the shutdown callback owns completion.</summary>
    private const string HandedOff = "handed_off";

    /// <summary>Command topics map directly to their supported shell pages.</summary>
    private static readonly Dictionary<string, ShellPage> CommandPages = new(StringComparer.Ordinal)
    {
        ["search"] = ShellPage.Search,
        ["apps"] = ShellPage.Search,
        ["run"] = ShellPage.Search,
        ["switch"] = ShellPage.Windows,
        ["windows"] = ShellPage.Windows,
        ["settings"] = ShellPage.Settings,
        ["controls"] = ShellPage.Controls,
        ["power"] = ShellPage.Power,
        ["notifications"] = ShellPage.Notifications,
        ["timer"] = ShellPage.Plans,
        ["todo"] = ShellPage.Plans,
        ["event"] = ShellPage.Plans,
        ["dock"] = ShellPage.Pins,
        ["layouts"] = ShellPage.Layouts,
        ["clipboard"] = ShellPage.Clipboard,
        ["shelf"] = ShellPage.Shelf,
        ["calendar"] = ShellPage.Calendar,
        ["help-panel"] = ShellPage.Help,
        ["access"] = ShellPage.Access,
        ["files"] = ShellPage.Files,
    };

    /// <summary>Tracks the pending.</summary>
    private readonly ConcurrentQueue<Action> _pending = new();

    /// <summary>Coalesces filesystem changes without creating one task per event.</summary>
    private readonly Channel<bool> _indexChanges = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { SingleReader = true, FullMode = BoundedChannelFullMode.DropOldest });

    /// <summary>Retains only the latest unprocessed query while a scan is in progress.</summary>
    private readonly Channel<(string Query, bool Files, long Generation)> _queries = Channel.CreateBounded<(string Query, bool Files, long Generation)>(
        new BoundedChannelOptions(1) { SingleReader = true, SingleWriter = true, FullMode = BoundedChannelFullMode.DropOldest });

    /// <summary>Current UI request and the last completed top results.</summary>
    private (string Query, bool Files) _requested = (string.Empty, false);

    /// <summary>Monotonic request identity prevents late same-text generations from being accepted.</summary>
    private long _queryGeneration;

    /// <summary>Identifies the single scan currently in progress on the ranking worker.</summary>
    private long _scanningGeneration;

    /// <summary>Reuses the worker's cancellation callback across query generations.</summary>
    private Func<bool>? _superseded;

    /// <summary>Last ranking delivered to the window thread.</summary>
    private IReadOnlyList<SearchResult> _matches = [];

    /// <summary>Latest complete generation shared with the single ranking consumer.</summary>
    private SearchIndex? _rankingIndex;

    /// <summary>Retains explicit repair requests while change notifications coalesce.</summary>
    private int _repairRequested;

    /// <summary>Retains one package refresh across a burst of shell messages.</summary>
    private int _packagesChanged;

    /// <summary>Stable launcher HWND captured on the owner thread before workers start.</summary>
    private nint _workerTarget;

    /// <summary>Cached owner-thread command adapter.</summary>
    private Func<string, string[], string?>? _executeRequest;

    /// <summary>Gets the bounded indexing roots and limits.</summary>
    internal SearchIndexOptions IndexOptions { get; init; } = new();

    /// <summary>Gets or sets the owner-thread reader of the shared Shell notification.</summary>
    internal Func<nuint, nint, bool>? ReadPackageChange { get; set; }

    /// <summary>Gets the index builder.</summary>
    internal Func<SearchIndexOptions, CancellationToken, SearchIndex>? CreateIndex { get; init; }

    /// <summary>Gets the explicit repair adapter for inventory failure simulation.</summary>
    internal Func<SearchIndexMonitor, CancellationToken, SearchIndex> RepairIndex { get; init; } = static (monitor, token) => monitor.Repair(token);

    /// <summary>Gets an isolated command endpoint override.</summary>
    internal string? CommandEndpoint { get; init; }

    /// <summary>Gets an optional command runner for platform failure simulation.</summary>
    internal Func<IpcServer, CancellationToken, Task>? RunCommandServer { get; init; }

    /// <summary>Gets the indexing task for bounded shutdown observation.</summary>
    internal Task IndexWorker { get; private set; } = Task.CompletedTask;

    /// <summary>Gets the command server task for bounded shutdown observation.</summary>
    internal Task CommandWorker { get; private set; } = Task.CompletedTask;

    /// <summary>Gets the ranking task for bounded shutdown observation.</summary>
    internal Task RankingWorker { get; private set; } = Task.CompletedTask;

    /// <summary>Gets the monitor lifetime for bounded shutdown observation.</summary>
    internal Task RefreshWorker { get; private set; } = Task.CompletedTask;

    /// <summary>Applies the same safe response boundary to a supplied native command adapter.</summary>
    /// <param name="request">The request envelope.</param>
    /// <param name="execute">The owning-thread command adapter.</param>
    /// <returns>The safe command response.</returns>
    internal static IpcResponse ProcessRequest(IpcRequest request, Func<string, string[], string?> execute)
    {
        if (request.ExpectedRevision.HasValue)
        {
            return new(request.RequestId, ErrorStatus, Error: new("unsupported_revision", "Conditional updates are unavailable."));
        }

        try
        {
            var result = execute(request.Command, request.Arguments);
            return result is null
                ? new(request.RequestId, ErrorStatus, Error: new("unsupported", "Unsupported command or arguments."))
                : new(request.RequestId, request.Command is "folder" or "quit" or "stop" ? HandedOff : "ok", Result: result);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return new(request.RequestId, ErrorStatus, Error: new("failed", "VeyloraRx could not complete the request."));
        }
    }

    /// <summary>Validates request metadata and translates failures into safe responses.</summary>
    /// <param name="request">The request.</param>
    /// <returns>The resulting process request value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal IpcResponse ProcessRequest(IpcRequest request) => ProcessRequest(request, _executeRequest ??= Execute);

    /// <summary>Starts local indexing and command handling off the UI thread.</summary>
    internal void StartWorkers()
    {
        Volatile.Write(ref _workerTarget, Panel);
        var token = _lifetime.Token;
        _model.Rank = Rank;
        IndexWorker = Task.Run(() => BuildIndex(token), token);
        CommandWorker = Task.Run(() => ListenAsync(token), token);
    }

    /// <summary>Builds the bounded file and application index on a worker.</summary>
    /// <param name="token">The token.</param>
    internal void BuildIndex(CancellationToken token)
    {
        try
        {
            if (CreateIndex is { } build)
            {
                PublishIndex(build(IndexOptions, token), token);
            }
            else
            {
                var monitor = CreateMonitor(token);
                RefreshWorker = RefreshIndexAsync(monitor, token);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Enqueue(() => _model.AddAlert("Search could not index your folders."));
        }
    }

    /// <summary>Completes the ranking stream when the host stops accepting input.</summary>
    internal void CompleteQueries()
    {
        _ = _queries.Writer.TryComplete();
        _ = _indexChanges.Writer.TryComplete();
    }

    /// <summary>Schedules one bounded explicit repair of all configured roots.</summary>
    internal void RequestRepair()
    {
        RequestDrives();
        _ = Interlocked.Exchange(ref _repairRequested, 1);
        _ = _indexChanges.Writer.TryWrite(true);
    }

    /// <summary>Publishes one new request and never waits for file ranking on the STA.</summary>
    /// <param name="query">Normalized launcher query.</param>
    /// <param name="files">Whether to include only files.</param>
    /// <returns>Ranked results for this exact request if available.</returns>
    internal IReadOnlyList<SearchResult> Rank(string query, bool files)
    {
        if (Volatile.Read(ref _queryGeneration) == 0 || _requested != (query, files))
        {
            if (files)
            {
                StartDrives();
            }

            _requested = (query, files);
            _matches = [];
            var generation = Interlocked.Increment(ref _queryGeneration);
            _ = _queries.Writer.TryWrite((query, files, generation));
        }

        return _matches;
    }

    /// <summary>Publishes a replacement without binding the previous index to the async worker lifetime.</summary>
    /// <param name="index">The latest immutable inventory.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void UseIndex(SearchIndex index) => Volatile.Write(ref _rankingIndex, index);

    /// <summary>Serializes index scans, discarding stale results before changing the selection.</summary>
    /// <param name="token">Session lifetime.</param>
    /// <returns>The worker lifetime.</returns>
    internal async Task RankAsync(CancellationToken token)
    {
        const int FileLimit = 60;
        while (await _queries.Reader.WaitToReadAsync(token).ConfigureAwait(false))
        {
            while (_queries.Reader.TryRead(out var request))
            {
                var current = Volatile.Read(ref _rankingIndex);
                _scanningGeneration = request.Generation;
                _superseded ??= IsSuperseded;
                var results = current?.Search(request.Query, FileLimit, request.Files, _superseded, token) ?? [];
                if (request.Files && Drives is not null)
                {
                    results = Drives.Search(request.Query, results, _superseded, token);
                }

                var generation = request.Generation;
                Enqueue(() =>
                {
                    if (Volatile.Read(ref _queryGeneration) == generation)
                    {
                        _matches = results;
                        if (State.Page == ShellPage.Search)
                        {
                            Refresh();
                        }
                    }
                });
            }
        }
    }

    /// <summary>Defers teardown until the shutdown reply has reached the caller.</summary>
    /// <param name="response">Completed request.</param>
    internal void OnDelivered(IpcResponse response)
    {
        if (response.Status == HandedOff && response.Result is "quit" or "stop")
        {
            Enqueue(static () => PostQuitMessage(0));
        }
    }

    /// <summary>Hosts the current-session pipe until cancellation.</summary>
    /// <param name="token">The token.</param>
    /// <returns>The resulting listen async value.</returns>
    internal async Task ListenAsync(CancellationToken token)
    {
        try
        {
            var server = new IpcServer(ReceiveAsync, OnDelivered) { IsolatedEndpoint = CommandEndpoint };
            if (RunCommandServer is { } run)
            {
                await run(server, token).ConfigureAwait(false);
            }
            else
            {
                await server.RunAsync(token).ConfigureAwait(false);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Enqueue(() => _model.AddAlert("The command endpoint is unavailable."));
        }
    }

    /// <summary>Posts a completed operation back to the shell thread.</summary>
    /// <param name="action">The action.</param>
    internal void Enqueue(Action action)
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        _pending.Enqueue(action);
        _ = PostMessage(Volatile.Read(ref _workerTarget), DrainMessage, 0, 0);
    }

    /// <summary>Executes a bounded batch of queued work.</summary>
    internal void Drain()
    {
        for (var count = 0; count < BatchSize && _pending.TryDequeue(out var action); count++)
        {
            action();
        }
    }

    /// <summary>Marshals a cancellable pipe request to the shell thread.</summary>
    /// <param name="request">The request.</param>
    /// <param name="token">The token.</param>
    /// <returns>The resulting receive async value.</returns>
    internal async ValueTask<IpcResponse> ReceiveAsync(IpcRequest request, CancellationToken token)
    {
        var completion = new TaskCompletionSource<IpcResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
        Enqueue(() =>
        {
            if (!token.IsCancellationRequested)
            {
                _ = completion.TrySetResult(ProcessRequest(request));
            }
        });
        return await completion.Task.WaitAsync(token).ConfigureAwait(false);
    }

    /// <summary>Creates a monitor and transfers ownership after successful initial discovery.</summary>
    /// <param name="token">Host lifetime.</param>
    /// <returns>The initialized monitor owned by the refresh worker.</returns>
    private SearchIndexMonitor CreateMonitor(CancellationToken token)
    {
        var monitor = new SearchIndexMonitor(IndexOptions, () => _ = _indexChanges.Writer.TryWrite(true));
        try
        {
            PublishIndex(monitor.Refresh(token), token);
            return monitor;
        }
        catch
        {
            monitor.Dispose();
            throw;
        }
    }

    /// <summary>Repairs dirty roots after a bounded debounce and releases watchers at shutdown.</summary>
    /// <param name="monitor">Owned inventory monitor.</param>
    /// <param name="token">Host lifetime.</param>
    /// <returns>The monitor lifetime.</returns>
    private async Task RefreshIndexAsync(SearchIndexMonitor monitor, CancellationToken token)
    {
        using (monitor)
        {
            while (await _indexChanges.Reader.WaitToReadAsync(token).ConfigureAwait(false))
            {
                const int DebounceMilliseconds = 100;
                await Task.Delay(DebounceMilliseconds, token).ConfigureAwait(false);
                _ = _indexChanges.Reader.TryRead(out _);

                try
                {
                    RefreshInventory(monitor, token);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
                {
                    Enqueue(() => _model.AddAlert("Search could not index your folders."));
                }
            }
        }
    }

    /// <summary>Invalidates old results on the owner thread before publishing a replacement.</summary>
    /// <param name="index">Complete immutable generation.</param>
    /// <param name="token">Host lifetime.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void PublishIndex(SearchIndex index, CancellationToken token) => Enqueue(() =>
    {
        UseIndex(index);
        _model.Rank = Rank;
        _model.Index = index;
        _matches = [];
        var generation = Interlocked.Increment(ref _queryGeneration);
        _ = _queries.Writer.TryWrite((_requested.Query, _requested.Files, generation));
        if (RankingWorker.IsCompleted)
        {
            RankingWorker = Task.Run(() => RankAsync(token), token);
        }

        Refresh();
    });

    /// <summary>Routes local commands and reports the resulting state.</summary>
    /// <param name="topic">The topic.</param>
    /// <param name="args">The args.</param>
    /// <returns>The resulting execute value.</returns>
    private string? Execute(string topic, string[] args)
    {
        if (!CommandTopics.TryParse(topic, out var parsed) || !CommandTopics.Validate(parsed, args))
        {
            return null;
        }

        if (args.Length > 0)
        {
            return WithArguments(topic, string.Join(' ', args));
        }

        switch (topic)
        {
            case "status" or "diagnose":
            {
                var currentMode = _recovery.IsActive ? "takeover" : "alongside";
                return _revealed ? "revealed" : currentMode;
            }

            case "reveal" or "restore":
            {
                Reveal();
                break;
            }

            case "resume":
            {
                ResumeRevealed();
                break;
            }

            case "quit" or "stop":
            {
                return topic;
            }

            case "layout":
            {
                return _model.Settings.Layout;
            }

            case "displays":
            {
                return _model.Settings.Displays;
            }

            case "theme":
            {
                return _model.Settings.Theme;
            }

            case "keys":
            {
                return "Ctrl+Alt+Space    Search    Ctrl+Shift+F11    Show Windows controls during takeover";
            }

            default:
            {
                return OpenTopic(topic);
            }
        }

        return topic;
    }

    /// <summary>Maps supported client topics to shell pages.</summary>
    /// <param name="topic">The topic.</param>
    /// <returns>The resulting open topic value.</returns>
    private string? OpenTopic(string topic)
    {
        var page = CommandPages[topic];
        Open(page);
        return page.ToString();
    }

    /// <summary>Executes supported commands with bounded text input.</summary>
    /// <param name="topic">The topic.</param>
    /// <param name="value">The value.</param>
    /// <returns>The resulting with arguments value.</returns>
    private string? WithArguments(string topic, string value)
    {
        switch (topic)
        {
            case "files":
            {
                _ = OpenExplorer(string.Empty);
                State.Close();
                break;
            }

            case "folder":
            {
                return OpenFolder(value);
            }

            case "search" or "run" or "access":
            {
                Open(topic == "access" ? ShellPage.Access : ShellPage.Search);
                SetText(value);
                break;
            }

            case "displays":
            {
                Preference(new(string.Empty, "screens", value));
                break;
            }

            case "layout" or "theme":
            {
                Preference(new(string.Empty, topic, value));
                break;
            }

            case "timer" or "todo" or "event":
            {
                if (!_model.Plans.Execute(topic == "timer" ? $"timer {value}" : $"+ {value}"))
                {
                    return null;
                }

                Refresh();
                break;
            }

            case "notify":
            {
                _model.AddAlert(value);
                Refresh();
                break;
            }
        }

        return topic;
    }

    /// <summary>Resumes takeover only after its controls were revealed.</summary>
    private void ResumeRevealed()
    {
        if (_revealed)
        {
            Resume();
        }
    }

    /// <summary>Observes a replacement request without retaining the old query in a delegate.</summary>
    /// <returns>Whether the active scan is stale.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool IsSuperseded() => Volatile.Read(ref _queryGeneration) != _scanningGeneration;

    /// <summary>Opens only an Explorer destination from the Windows access catalogue.</summary>
    /// <param name="id">The validated control identifier.</param>
    /// <returns>The delegated destination, or null for unknown identifiers.</returns>
    private string? OpenFolder(string id)
    {
        if (!WindowsShortcuts.Folders.ContainsKey(id))
        {
            return null;
        }

        ExecuteControl(id);
        return id;
    }

    /// <summary>Unlocks shared memory immediately and wakes only the debounce worker.</summary>
    /// <param name="word">Shell notification handle.</param>
    /// <param name="data">Originating process.</param>
    private void OnPackageChange(nuint word, nint data)
    {
        if (ReadPackageChange?.Invoke(word, data) != true)
        {
            return;
        }

        _ = Interlocked.Exchange(ref _packagesChanged, 1);
        _ = _indexChanges.Writer.TryWrite(true);
    }

    /// <summary>Preserves concurrent root changes and avoids reranking an unchanged package set.</summary>
    /// <param name="monitor">Single-writer search inventory.</param>
    /// <param name="token">Host lifetime.</param>
    private void RefreshInventory(SearchIndexMonitor monitor, CancellationToken token)
    {
        var packages = Interlocked.Exchange(ref _packagesChanged, 0) != 0;
        if (Interlocked.Exchange(ref _repairRequested, 0) != 0)
        {
            PublishIndex(RepairIndex(monitor, token), token);
            return;
        }

        var previous = monitor.Current;
        var next = monitor.Refresh(token);
        if (packages)
        {
            next = monitor.RefreshApplications(Windows.PackageCatalog.Prefix, token);
        }

        if (!ReferenceEquals(next, previous))
        {
            PublishIndex(next, token);
        }
    }
}
