// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Text.Json;
using VeyloraRx.Core;
using VeyloraRx.Recovery;
using VeyloraRx.Search;

namespace VeyloraRx.Tests;

/// <summary>Verifies worker ordering on an unactivated desktop and private input roots.</summary>
public sealed partial class DesktopTests
{
    /// <summary>Shared worker fixture value.</summary>
    private const string WorkerAlpha = "alpha";

    /// <summary>Shared worker fixture value.</summary>
    private const string WorkerStatus = "status";

    /// <summary>Timer command.</summary>
    private const string WorkerTimer = "timer";

    /// <summary>Indicates that the receiving component still owns completion.</summary>
    private const string WorkerHandoff = "handed_off";

    /// <summary>Shared worker fixture value.</summary>
    private const string WorkerSearch = "search";

    /// <summary>Shared worker fixture value.</summary>
    private const string WorkerAccess = "access";

    /// <summary>Shared worker fixture value.</summary>
    private const string WorkerUnsupported = "unsupported";

    /// <summary>Shared worker fixture value.</summary>
    private const string WorkerInvalid = "invalid";

    /// <summary>Bounded worker wait.</summary>
    private const int WorkerTimeoutMilliseconds = 5_000;

    /// <summary>Records typed comparisons for asynchronous TUnit assertions on the test thread.</summary>
    [ThreadStatic]
    private static List<string>? _workerChecks;

    /// <summary>Verifies indexing, latest-query publication, command marshaling and teardown.</summary>
    /// <returns>The asynchronous scenario.</returns>
    [Test]
    public async Task IsolatedWorkers()
    {
        var result = new TaskCompletionSource<List<string>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() => RunIsolated(result, ExerciseWorkers)) { IsBackground = true };
        thread.Start();
        const int TimeoutSeconds = 30;
        var checks = await result.Task.WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds));
        const int PairSize = 2;
        for (var index = 0; index < checks.Count; index += PairSize)
        {
            await Assert.That(checks[index]).IsEqualTo(checks[index + 1]);
        }
    }

    /// <summary>Uses a temporary index and an isolated, current-user pipe.</summary>
    /// <returns>The completed scenario marker.</returns>
    private static List<string> ExerciseWorkers()
    {
        var root = Directory.CreateTempSubdirectory("VeyloraRx-workers-");
        _workerChecks = [];
        try
        {
            var inputs = Directory.CreateDirectory(Path.Combine(root.FullName, "inputs"));
            File.WriteAllText(Path.Combine(inputs.FullName, "alpha.txt"), string.Empty);
            File.WriteAllText(Path.Combine(inputs.FullName, "beta.txt"), "beta");
            string[] roots = [inputs.FullName];
            var options = new SearchIndexOptions { ApplicationRoots = [], FileRoots = roots };
            using var model = new ShellModel(root.FullName, root.FullName);
            using var recovery = new RecoverySession(new NoTakeover());
            var host = new Desktop(model, recovery) { IndexOptions = options, CommandEndpoint = $"VeyloraRx.Tests.{Guid.NewGuid():N}" };
            try
            {
                host.Prepare(true);
                _ = VeyloraRx.NativeMethods.SendMessage(host.Bar, Desktop.PackagesMessage, 0, 0);
                TraceWorkerRanking(host, model, SearchIndex.Build(options));
                TraceWorkerQueue(host);
                host.StartWorkers();
                WaitWorker(host, () => host.IndexWorker.IsCompleted && model.Index is not null);
                const int FileCount = 2;
                CheckWorker(model.Index!.Count, FileCount);
                TraceWorkerIndexChanges(host, model, inputs.FullName);
                TraceWorkerRepair(host, model, roots);
                var replies = new ConcurrentQueue<string>();
                var client = CallWorkerPipe(host.CommandEndpoint!, replies);
                WaitWorker(host, () => client.IsCompleted);
                CheckWorker(replies.TryDequeue(out var reply), true);
                CheckWorker(reply, "alongside");
                TraceWorkerCommands(host);
                TracePanelCommands(host, model);
                host.CompleteQueries();
                WaitWorker(host, () => host.RankingWorker.IsCompleted);
                CheckWorker(host.RankingWorker.IsCompletedSuccessfully, true);
                TraceWorkerFailures(root.FullName, recovery);
                TraceWorkerDiscoveryBoundaries(root.FullName, recovery);
                TraceWorkerUncaught(root.FullName, recovery);
            }
            finally
            {
                host.Dispose();
            }

            host.Enqueue(static () => throw new InvalidOperationException("Disposed work ran."));
            host.Drain();
            WaitWorker(host, () => host.CommandWorker.IsCompleted);
            CheckWorker(host.CommandWorker.IsCompletedSuccessfully, true);
            CheckWorker(host.IndexWorker.IsCompletedSuccessfully, true);
            WaitWorker(host, () => host.RefreshWorker.IsCompleted);
            CheckWorker(host.RefreshWorker.IsCompletedSuccessfully, true);
            return _workerChecks;
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Checks live creation and removal against an unchanged launcher query.</summary>
    /// <param name="host">The private host.</param>
    /// <param name="model">The owner-thread model.</param>
    /// <param name="root">Watched test directory.</param>
    private static void TraceWorkerIndexChanges(Desktop host, ShellModel model, string root)
    {
        WaitWorker(host, () => host.Rank(WorkerAlpha, true).Count == 1);
        var original = model.Index;
        File.WriteAllText(Path.Combine(root, "alpha-new.txt"), "new generation");
        WaitWorker(host, () => model.Index != original && host.Rank(WorkerAlpha, true).Count == 2);
        original = model.Index;
        File.Delete(Path.Combine(root, "alpha-new.txt"));
        WaitWorker(host, () => model.Index != original && host.Rank(WorkerAlpha, true).Count == 1);
        CheckWorker(host.Rank(WorkerAlpha, true)[0].Title, "alpha.txt");
    }

    /// <summary>Exercises explicit repairs, recoverable errors and retained immutable results.</summary>
    /// <param name="host">Private host.</param>
    /// <param name="model">Owner-thread model.</param>
    /// <param name="roots">Mutable test discovery configuration.</param>
    private static void TraceWorkerRepair(Desktop host, ShellModel model, string[] roots)
    {
        var root = roots[0];
        var original = model.Index;
        var alerts = model.Alerts.Count;
        roots[0] = "\0";
        host.RequestRepair();
        WaitWorker(host, () => model.Alerts.Count > alerts);
        CheckWorker(ReferenceEquals(model.Index, original), true);
        roots[0] = root;
        host.RequestRepair();
        WaitWorker(host, () => model.Index != original);
        const int FileCount = 2;
        CheckWorker(model.Index!.Count, FileCount);
    }

    /// <summary>Exercises stale results, repeated queries and closed/open page publication.</summary>
    /// <param name="host">The private host.</param>
    /// <param name="model">The observed model.</param>
    /// <param name="index">The immutable test generation.</param>
    private static void TraceWorkerRanking(Desktop host, ShellModel model, SearchIndex index)
    {
        using var cancellation = new CancellationTokenSource();
        CheckWorker(host.Rank(WorkerAlpha, true).Count, 0);
        host.UseIndex(index);
        var ranking = host.RankAsync(cancellation.Token);
        CheckWorker(host.Rank("beta", true).Count, 0);
        CheckWorker(host.Rank("beta", false).Count, 0);
        CheckWorker(host.Rank("beta", true).Count, 0);
        WaitWorker(host, () => host.Rank("beta", true).Count == 1);
        CheckWorker(host.Rank("beta", true)[0].Title.StartsWith("beta", StringComparison.Ordinal), true);
        model.Index = index;
        model.Rank = host.Rank;
        model.State.Open(ShellPage.Search);
        model.State.SetQuery("/alpha");
        WaitWorker(host, () => model.Rows.Exists(static row => row.Title.StartsWith(WorkerAlpha, StringComparison.Ordinal)));
        cancellation.Cancel();
        WaitWorker(host, () => ranking.IsCompleted);
        CheckWorker(ranking.IsCanceled, true);
        model.State.Close();
    }

    /// <summary>Checks bounded draining and both completed and canceled pipe requests.</summary>
    /// <param name="host">The private host.</param>
    private static void TraceWorkerQueue(Desktop host)
    {
        const int FirstBatch = 16;
        const int AllActions = 17;
        var actions = 0;
        for (var index = 0; index < AllActions; index++)
        {
            host.Enqueue(() => actions++);
        }

        host.Drain();
        CheckWorker(actions, FirstBatch);
        host.Drain();
        CheckWorker(actions, AllActions);
        var replies = new ConcurrentQueue<string>();
        var received = ObserveWorkerReply(host.ReceiveAsync(new(1, "direct", WorkerStatus, []), CancellationToken.None), replies);
        WaitWorker(host, () => received.IsCompleted);
        CheckWorker(replies.TryDequeue(out var reply), true);
        CheckWorker(reply, "ok");
        using var canceled = new CancellationTokenSource();
        var ignored = host.ReceiveAsync(new(1, "canceled", "notify", ["must not run"]), canceled.Token).AsTask();
        canceled.Cancel();
        WaitWorker(host, () => ignored.IsCompleted);
        CheckWorker(ignored.IsCanceled, true);
        host.OnDelivered(new("unused", "ok", Result: WorkerStatus));
        host.OnDelivered(new("folder", WorkerHandoff, Result: "downloads"));
        host.OnDelivered(new("quit", WorkerHandoff, Result: "quit"));
        host.Drain();
        CheckWorker(host.Pump(), 0);
        host.OnDelivered(new("stop", WorkerHandoff, Result: "stop"));
        host.Drain();
        CheckWorker(host.Pump(), 0);
    }

    /// <summary>Checks each panel command and alias against the actual open page.</summary>
    /// <param name="host">The private host.</param>
    /// <param name="model">The observed shell state.</param>
    private static void TracePanelCommands(Desktop host, ShellModel model)
    {
        (string Command, ShellPage Page)[] routes =
        [
            (WorkerSearch, ShellPage.Search), ("run", ShellPage.Search), ("apps", ShellPage.Search),
            ("switch", ShellPage.Windows), ("windows", ShellPage.Windows), ("settings", ShellPage.Settings),
            ("controls", ShellPage.Controls), ("power", ShellPage.Power), ("notifications", ShellPage.Notifications),
            (WorkerTimer, ShellPage.Plans), ("todo", ShellPage.Plans), ("event", ShellPage.Plans), ("plans", ShellPage.Plans),
            ("pins", ShellPage.Pins), ("dock", ShellPage.Pins), ("layouts", ShellPage.Layouts),
            ("clipboard", ShellPage.Clipboard), ("shelf", ShellPage.Shelf), ("calendar", ShellPage.Calendar),
            ("help-panel", ShellPage.Help), (WorkerAccess, ShellPage.Access), ("files", ShellPage.Files), ("performance", ShellPage.Performance),
        ];
        foreach (var (command, page) in routes)
        {
            var response = host.ProcessRequest(new(1, "panel", command, []));
            CheckWorker(response.Status, "ok");
            CheckWorker(response.Result, page.ToString());
            CheckWorker(model.State.Page, page);
        }

        CheckWorker(host.OpenTopic(Ipc.CommandTopic.Unknown, WorkerInvalid, "ignored") is null, true);
        CheckWorker(model.State.Page, ShellPage.Performance);
        foreach (var command in new[] { WorkerAccess, WorkerSearch, "run" })
        {
            var response = host.ProcessRequest(new(1, "filter", command, ["screen", "reader"]));
            CheckWorker(response.Result, command);
            CheckWorker(model.State.Page, command == WorkerAccess ? ShellPage.Access : ShellPage.Search);
            CheckWorker(model.State.Query, "screen reader");
        }
    }

    /// <summary>Covers safe command routing without invoking external applications.</summary>
    /// <param name="host">The private host.</param>
    private static void TraceWorkerCommands(Desktop host)
    {
        foreach (var command in new[]
        {
            WorkerStatus, "diagnose", "layout", "displays", "theme", "keys", "quit", "stop", "reveal", "restore", "resume",
        })
        {
            CheckWorker(host.ProcessRequest(new(1, "route", command, [])).Status, command is "quit" or "stop" ? WorkerHandoff : "ok");
        }

        const int OversizeInput = 1025;
        const string Layout = "layout";
        CheckWorker(host.ProcessRequest(new(1, Layout, Layout, ["Compact"])).Status, "ok");
        CheckWorker(host.ProcessRequest(new(1, "display", "displays", ["Primary"])).Status, "ok");
        CheckWorker(host.ProcessRequest(new(1, WorkerTimer, WorkerTimer, ["0"])).Error!.Code, WorkerUnsupported);
        CheckWorker(host.ProcessRequest(new(1, WorkerAccess, WorkerAccess, ["network", "settings"])).Status, "ok");
        CheckWorker(host.ProcessRequest(new(1, WorkerInvalid, WorkerStatus, ["unexpected"])).Error!.Code, WorkerUnsupported);
        CheckWorker(host.ProcessRequest(new(1, WorkerInvalid, WorkerSearch, ["line\nbreak"])).Error!.Code, WorkerUnsupported);
        CheckWorker(host.ProcessRequest(new(1, WorkerInvalid, "missing", [])).Error!.Code, WorkerUnsupported);
        CheckWorker(host.ProcessRequest(new(1, WorkerInvalid, WorkerSearch, [new string('x', OversizeInput)])).Error!.Code, WorkerUnsupported);
        foreach (var exception in WorkerErrors())
        {
            CheckWorker(Desktop.ProcessRequest(new(1, "failure", "test", []), (_, _) => throw exception).Error!.Code, "failed");
        }
    }

    /// <summary>Exercises recoverable index and endpoint failures using injected adapters.</summary>
    /// <param name="root">The test-owned state directory.</param>
    /// <param name="recovery">The non-takeover platform.</param>
    private static void TraceWorkerFailures(string root, RecoverySession recovery)
    {
        foreach (var exception in WorkerErrors())
        {
            using var model = new ShellModel(root, root);
            using var host = new Desktop(model, recovery) { CreateIndex = (_, _) => throw exception, RunCommandServer = (_, _) => Task.FromException(exception) };
            if (exception is not InvalidOperationException)
            {
                host.BuildIndex(CancellationToken.None);
                host.Drain();
                CheckWorker(model.Alerts.Count, 1);
            }

            if (exception is ArgumentException)
            {
                continue;
            }

            var listening = host.ListenAsync(CancellationToken.None);
            WaitWorker(host, () => listening.IsCompleted);
            CheckWorker(listening.IsCompletedSuccessfully, true);
            CheckWorker(model.Alerts[^1], "The command endpoint is unavailable.");
        }
    }

    /// <summary>Preserves injected builders and releases canceled initial monitor discovery.</summary>
    /// <param name="root">Private model root.</param>
    /// <param name="recovery">Inert recovery platform.</param>
    private static void TraceWorkerDiscoveryBoundaries(string root, RecoverySession recovery)
    {
        using var model = new ShellModel(root, root);
        using var injected = new Desktop(model, recovery) { CreateIndex = static (_, token) => SearchIndex.Build(new() { ApplicationRoots = [], FileRoots = [] }, token) };
        injected.BuildIndex(CancellationToken.None);
        injected.Drain();
        CheckWorker(model.Index!.Count, 0);
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        using var host = new Desktop(model, recovery) { IndexOptions = new() { ApplicationRoots = [], FileRoots = [] } };
        var observed = false;
        try
        {
            host.BuildIndex(canceled.Token);
        }
        catch (OperationCanceledException)
        {
            observed = true;
        }

        CheckWorker(observed, true);
        TraceWorkerMonitorFailures(root, recovery);
    }

    /// <summary>Checks every recoverable repair failure and cancellation releases the monitor.</summary>
    /// <param name="root">Private model root.</param>
    /// <param name="recovery">Inert recovery platform.</param>
    private static void TraceWorkerMonitorFailures(string root, RecoverySession recovery)
    {
        foreach (var error in WorkerErrors())
        {
            using var model = new ShellModel(root, root);
            using var cancellation = new CancellationTokenSource();
            using var host = new Desktop(model, recovery) { IndexOptions = new() { ApplicationRoots = [], FileRoots = [] }, RepairIndex = (_, _) => throw error };
            host.BuildIndex(cancellation.Token);
            host.Drain();
            host.RequestRepair();
            if (error is InvalidOperationException)
            {
                WaitWorker(host, () => host.RefreshWorker.IsFaulted);
                CheckWorker(host.RefreshWorker.Exception!.InnerException!.GetType(), typeof(InvalidOperationException));
            }
            else
            {
                WaitWorker(host, () => model.Alerts.Count > 0);
                cancellation.Cancel();
                WaitWorker(host, () => host.RefreshWorker.IsCanceled);
            }
        }
    }

    /// <summary>Observes uncaught failure families and validates private endpoint names.</summary>
    /// <param name="root">The test-owned state root.</param>
    /// <param name="recovery">The inert recovery adapter.</param>
    private static void TraceWorkerUncaught(string root, RecoverySession recovery)
    {
        using var model = new ShellModel(root, root);
        using var host = new Desktop(model, recovery) { CreateIndex = static (_, _) => throw new InvalidOperationException(), RunCommandServer = static (_, _) => Task.CompletedTask };
        var propagated = false;
        try
        {
            host.BuildIndex(CancellationToken.None);
        }
        catch (InvalidOperationException)
        {
            propagated = true;
        }

        CheckWorker(propagated, true);
        var successful = host.ListenAsync(CancellationToken.None);
        WaitWorker(host, () => successful.IsCompleted);
        CheckWorker(successful.IsCompletedSuccessfully, true);
        const int Oversize = 201;
        foreach (var name in new[] { "unowned", $"VeyloraRx.Tests.{new string('x', Oversize)}", "VeyloraRx.Tests./remote" })
        {
            using var invalid = new Desktop(model, recovery) { CommandEndpoint = name };
            var errors = new ConcurrentQueue<string>();
            var failed = ObserveWorkerFailure(invalid.ListenAsync(CancellationToken.None), errors);
            WaitWorker(invalid, () => failed.IsCompleted);
            CheckWorker(errors.TryDequeue(out var error), true);
            CheckWorker(error, nameof(ArgumentException));
        }
    }

    /// <summary>Returns real platform failure families handled at the worker boundaries.</summary>
    /// <returns>The fixture errors.</returns>
    private static Exception[] WorkerErrors() => [new IOException(), new UnauthorizedAccessException(), new ArgumentException(), new InvalidOperationException()];

    /// <summary>Waits while keeping all model work on its owner thread.</summary>
    /// <param name="host">The owner-thread host.</param>
    /// <param name="completed">The bounded completion predicate.</param>
    private static void WaitWorker(Desktop host, Func<bool> completed)
    {
        var finished = SpinWait.SpinUntil(
            () =>
            {
                host.Drain();
                return completed();
            },
            WorkerTimeoutMilliseconds);
        CheckWorker(finished, true);
    }

    /// <summary>Uses TUnit assertions on the isolated desktop thread.</summary>
    /// <typeparam name="T">The compared type.</typeparam>
    /// <param name="actual">The observed value.</param>
    /// <param name="expected">The required value.</param>
    private static void CheckWorker<T>(T actual, T expected)
    {
        _workerChecks!.Add(Convert.ToString(actual, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty);
        _workerChecks.Add(Convert.ToString(expected, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty);
    }

    /// <summary>Observes marshaled replies without blocking the owner thread.</summary>
    /// <param name="response">The pending reply.</param>
    /// <param name="replies">The safe status output.</param>
    /// <returns>The observation task.</returns>
    private static async Task ObserveWorkerReply(ValueTask<VeyloraRx.Ipc.IpcResponse> response, ConcurrentQueue<string> replies) => replies.Enqueue((await response).Status);

    /// <summary>Records a worker failure without blocking the owner thread.</summary>
    /// <param name="operation">The failing operation.</param>
    /// <param name="errors">The typed error output.</param>
    /// <returns>The observation task.</returns>
    private static async Task ObserveWorkerFailure(Task operation, ConcurrentQueue<string> errors)
    {
        try
        {
            await operation;
        }
        catch (Exception error)
        {
            errors.Enqueue(error.GetType().Name);
        }
    }

    /// <summary>Exchanges one bounded request with the test-owned endpoint.</summary>
    /// <param name="endpoint">The isolated pipe.</param>
    /// <param name="replies">The safe output queue.</param>
    /// <returns>The exchange task.</returns>
    private static async Task CallWorkerPipe(string endpoint, ConcurrentQueue<string> replies)
    {
        const int TimeoutSeconds = 5;
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        await using var pipe = new NamedPipeClientStream(".", endpoint, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        await pipe.ConnectAsync(cancellation.Token);
        var payload = "{\"version\":1,\"requestId\":\"worker\",\"command\":\"status\",\"arguments\":[]}"u8.ToArray();
        var header = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(header, payload.Length);
        await pipe.WriteAsync(header, cancellation.Token);
        await pipe.WriteAsync(payload, cancellation.Token);
        await pipe.ReadExactlyAsync(header, cancellation.Token);
        var reply = new byte[BinaryPrimitives.ReadInt32LittleEndian(header)];
        await pipe.ReadExactlyAsync(reply, cancellation.Token);
        using var json = JsonDocument.Parse(reply);
        replies.Enqueue(json.RootElement.GetProperty("result").GetString()!);
    }
}
