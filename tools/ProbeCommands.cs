// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:project ../src/VeyloraRx.Ipc/VeyloraRx.Ipc.csproj
#:property TargetFramework=net11.0-windows

using System.Diagnostics;
using System.IO.Pipes;
using System.Text.Json;
using VeyloraRx.Ipc;
using VeyloraRx.Verification;

const int WaitMilliseconds = 15_000;

const string Client = "VeyloraRxCtl.exe";

const string Host = "VeyloraRx.exe";

const string Product = "VeyloraRx";

const string Theme = "theme";

const string Layout = "layout";

const string Displays = "displays";

const string Appointment = "event";

const string Countdown = "timer";

const string BreakTitle = "Break";

const string Status = "status";

const string Error = "error";

const string Unsupported = "unsupported";

const string Todo = "todo";

const string Alongside = "alongside";

const string Success = "ok";

const int UsageError = 2;

if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true"
    || Environment.GetEnvironmentVariable("VEYLORARX_RUNNER") != "github-hosted"
    || string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("RUNNER_TEMP")))
{
    throw new InvalidOperationException("This probe requires the disposable GitHub-hosted Windows verification job.");
}

var settings = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Product, "settings.json");

var local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Product);

var plans = Path.Combine(local, "plans.json");

if (File.Exists(settings) || File.Exists(plans) || Directory.Exists(Path.Combine(local, "recovery"))
    || Process.GetProcessesByName(Product).Length != 0)
{
    throw new InvalidOperationException("The hosted runner must have a fresh shell profile and no running instance.");
}

ProbeCommands.Offline(Expect);

ProbeCommands.VerifyPanels(Call(["destinations", ProbeCommands.Panel]), Console.Out);

RunSession(false);

RunSession(true);

var output = Console.Out;

output.WriteLine("Packaged safe-mode preference, plan, rejection and restart checks passed.");

void RunSession(bool restart)
{
    using var host = Process.Start(new ProcessStartInfo(Preview(Host), "--safe") { UseShellExecute = false })!;
    try
    {
        WaitForHost(host);
        if (!restart)
        {
            Expect(0, Success, Theme, Theme, "Windows11Dark");
            Expect(0, Success, Layout, Layout, "Compact");
            Expect(0, Success, Displays, Displays, "Primary");
            Expect(0, Success, Todo, Todo, "Review", "notes");
            Expect(0, Success, Appointment, Appointment, "Planning", "2099-01-01", "12:00", "tz:UTC");
            Expect(0, Success, Countdown, Countdown, "15", BreakTitle);
            VerifyRejections();
            Expect(0, Success, ProbeCommands.Access, ProbeCommands.Access, "id:task-manager");
        }
        else
        {
            // Force a fresh write from the reloaded plan book to prove the old rows survived startup.
            Expect(0, Success, Todo, Todo, "Reloaded");
        }

        Expect(0, Success, "Windows11Dark", Theme);
        Expect(0, Success, "Compact", Layout);
        Expect(0, Success, "Primary", Displays);
        ProbeCommands.VerifyPlans(plans, restart);
        Expect(0, Success, "Ctrl+Shift+K    Explorer    Duplicate tab", "keys", "duplicate", "tab");
        Expect(0, Success, ProbeCommands.Reveal, ProbeCommands.Reveal);
        Expect(0, Success, "revealed", Status);
        Expect(0, Success, ProbeCommands.Resume, ProbeCommands.Resume);
        Expect(0, Success, Alongside, Status);
        var shutdown = restart ? "stop" : "quit";
        Expect(0, "handed_off", shutdown, shutdown);
        if (!host.WaitForExit(WaitMilliseconds) || host.WaitForExitStatus().ExitCode != 0)
        {
            throw new InvalidOperationException("The packaged shell did not exit cleanly.");
        }
    }
    finally
    {
        if (!host.HasExited)
        {
            // Only the process started above belongs to the probe.
            host.Kill();
            _ = host.WaitForExit(WaitMilliseconds);
        }
    }
}

void VerifyRejections()
{
    var savedSettings = File.ReadAllBytes(settings);
    var savedPlans = File.ReadAllBytes(plans);
    foreach (var topic in new[] { Theme, Layout, Displays })
    {
        Expect(1, Error, "failed", topic, "InvalidValue");
        ProbeCommands.Preference(Expect, topic);
    }

    Expect(1, Error, Unsupported, Appointment, "Undated");
    Expect(1, Error, Unsupported, Appointment, "Invalid", "tomorrow", "25:00");
    Expect(1, Error, Unsupported, Todo, "Wrong", "tomorrow", "12:00");
    Expect(1, Error, Unsupported, Countdown, "0", BreakTitle);
    Expect(1, Error, Unsupported, ProbeCommands.Panel, "missing-destination");
    ProbeCommands.Rejections(Expect);
    ProbeCommands.VerifyTransportAsync().GetAwaiter().GetResult();
    Expect(0, Success, Alongside, Status);
    Expect(UsageError, Error, ProbeCommands.InvalidUsage, "files", "window", ProbeCommands.Extra);
    if (!savedSettings.AsSpan().SequenceEqual(File.ReadAllBytes(settings)) || !savedPlans.AsSpan().SequenceEqual(File.ReadAllBytes(plans)))
    {
        throw new InvalidDataException("A rejected command modified persisted state.");
    }
}

static string Preview(string executable) => Path.Combine(Environment.GetEnvironmentVariable("RUNNER_TEMP")!, "preview", executable);

static void WaitForHost(Process host)
{
    const int StartupSeconds = 45;
    const int PollMilliseconds = 200;
    var start = Stopwatch.GetTimestamp();
    while (!host.HasExited && Stopwatch.GetElapsedTime(start) < TimeSpan.FromSeconds(StartupSeconds))
    {
        var reply = Call([Status]);
        if (reply == (0, Success, Alongside) && !host.HasExited)
        {
            return;
        }

        if (reply is not (1, Error, "timed_out" or "not_running"))
        {
            throw new InvalidOperationException($"Unexpected startup reply {reply}.");
        }

        Thread.Sleep(PollMilliseconds);
    }

    throw new TimeoutException("Safe-mode startup failed.");
}

static void Expect(int code, string status, string value, params string[] command)
{
    var reply = Call(command);
    if (reply != (code, status, value))
    {
        throw new InvalidOperationException($"{string.Join(' ', command)} returned {reply}, expected {(code, status, value)}.");
    }
}

static (int Exit, string Status, string Value) Call(string[] command)
{
    var start = new ProcessStartInfo(Preview(Client)) { UseShellExecute = false, RedirectStandardOutput = true };
    foreach (var argument in command)
    {
        start.ArgumentList.Add(argument);
    }

    start.ArgumentList.Add("--json");
    using var cli = Process.Start(start)!;
    var output = cli.StandardOutput.ReadToEndAsync();
    if (!cli.WaitForExit(WaitMilliseconds))
    {
        cli.Kill();
        throw new TimeoutException(command[0]);
    }

    using var json = JsonDocument.Parse(output.GetAwaiter().GetResult());
    var root = json.RootElement;
    var status = root.GetProperty(Status).GetString()!;
    var value = status == Error ? root.GetProperty(Error).GetProperty("code") : root.GetProperty("result");
    return (cli.WaitForExitStatus().ExitCode, status, value.GetString()!);
}

namespace VeyloraRx.Verification
{
    /// <summary>Exercises local discovery and input rejection on the packaged client.</summary>
    internal static class ProbeCommands
    {
        /// <summary>Classic Windows panel topic.</summary>
        internal const string Panel = "panel";

        /// <summary>Shared access argument.</summary>
        internal const string Access = "access";

        /// <summary>Shared reveal argument.</summary>
        internal const string Reveal = "reveal";

        /// <summary>Shared resume argument.</summary>
        internal const string Resume = "resume";

        /// <summary>Shared shortcuts argument.</summary>
        internal const string Shortcuts = "shortcuts";

        /// <summary>Shared extra argument.</summary>
        internal const string Extra = "extra";

        /// <summary>CLI input error code.</summary>
        internal const string InvalidUsage = "invalid_usage";

        /// <summary>Maximum request argument count.</summary>
        private const int ArgumentLimit = 128;

        /// <summary>Persisted plan title.</summary>
        private const string Title = "Title";

        /// <summary>Persisted plan kind.</summary>
        private const string Kind = "Kind";

        /// <summary>Host status command.</summary>
        private const string StatusTopic = "status";

        /// <summary>CLI input error status.</summary>
        private const int UsageError = 2;

        /// <summary>Checks preference syntax before the host validates known names.</summary>
        /// <param name="expect">Packaged client assertion.</param>
        /// <param name="topic">Preference command.</param>
        internal static void Preference(Action<int, string, string, string[]> expect, string topic)
        {
            const int OverLimit = 1025;
            const string Failure = "error";
            foreach (var input in new[] { string.Empty, " ", "a\rb", new string('x', OverLimit) })
            {
                expect(UsageError, Failure, InvalidUsage, [topic, input]);
            }

            expect(UsageError, Failure, InvalidUsage, [topic, Extra, "value"]);
        }

        /// <summary>Verifies the published client can discover classic Windows panels without a host.</summary>
        /// <param name="reply">Machine-readable command output.</param>
        /// <param name="output">Verification log.</param>
        /// <exception cref="InvalidDataException">The packaged panel list is incomplete or ambiguous.</exception>
        internal static void VerifyPanels((int Exit, string Status, string Value) reply, TextWriter output)
        {
            const int PanelCount = 28;
            var rows = reply.Value.Split(Environment.NewLine);
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var row in rows)
            {
                var fields = row.Split('\t');
                if (fields.Length != 2 || string.IsNullOrWhiteSpace(fields[1]) || !names.Add(fields[0]))
                {
                    throw new InvalidDataException($"Unexpected Control Panel listing {row}.");
                }
            }

            string[] expected =
            [
                "panel recovery",
                "panel sound",
                "panel storage-spaces",
                "panel sync-center",
                "panel security-maintenance",
                "panel firewall",
                "panel user-accounts",
                "panel remote-apps",
                "panel mobility",
                "panel pen-touch",
                "panel tablet-pc",
                "panel phone-modem",
            ];
            if (reply.Exit != 0 || reply.Status != "ok" || names.Count != PanelCount || !names.IsSupersetOf(expected))
            {
                throw new InvalidDataException("The packaged client did not list all expected Control Panel commands.");
            }

            output.WriteLine($"Verified {names.Count} unique Control Panel routes without a running desktop.");
        }

        /// <summary>Checks offline lookup before the desktop process exists.</summary>
        /// <param name="expect">Packaged client assertion.</param>
        internal static void Offline(Action<int, string, string, string[]> expect)
        {
            const int Maximum = 1024;
            const string Error = "error";
            var limit = new string('a', Maximum);
            var excess = $"{limit}a";
            expect(0, "ok", "access id:task-manager\tCtrl + Shift + Esc\tTask Manager", [Shortcuts, "Ctrl+Shift+Esc"]);
            expect(0, "ok", string.Empty, [Shortcuts, limit]);
            expect(0, "ok", string.Empty, [Shortcuts, .. Enumerable.Repeat("zzzz", ArgumentLimit)]);
            expect(UsageError, Error, InvalidUsage, ["keys", .. Enumerable.Repeat("x", ArgumentLimit + 1)]);
            expect(UsageError, Error, InvalidUsage, ["notify"]);
            expect(UsageError, Error, InvalidUsage, ["STATUS"]);
            expect(UsageError, Error, InvalidUsage, ["unknown-topic"]);
            expect(UsageError, Error, InvalidUsage, ["files", "Window"]);
            foreach (var topic in new[]
            {
                "help", "--help", "-h", "version", "--version", StatusTopic, "stop", "settings", "dock", "controls",
                "notifications", "switch", "windows", "apps", "power", Reveal, Resume, "restore", "diagnose",
                "quit", "layouts", "clipboard", "shelf", "calendar", "help-panel", "performance", "plans", "pins",
            })
            {
                expect(UsageError, Error, InvalidUsage, [topic, Extra]);
            }

            foreach (var topic in new[] { Shortcuts, "destinations", "keys", "search", "run", Access, "timer", "todo", "event", "notify" })
            {
                expect(UsageError, Error, InvalidUsage, [topic, excess]);
                expect(UsageError, Error, InvalidUsage, [topic, limit, string.Empty]);
                expect(UsageError, Error, InvalidUsage, [topic, " ", "\t"]);
                expect(UsageError, Error, InvalidUsage, [topic, "a\nb"]);
                expect(UsageError, Error, InvalidUsage, [topic, "a\rb"]);
            }
        }

        /// <summary>Exercises the packaged listener independently of client argument validation.</summary>
        /// <returns>Completion after all listener lanes have been reclaimed.</returns>
        /// <exception cref="InvalidDataException">A request returned an unexpected response.</exception>
        internal static async Task VerifyTransportAsync()
        {
            const int Lanes = 8;
            const int TimeoutSeconds = 20;
            using var lifetime = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
            var token = lifetime.Token;
            var name = Endpoint.ForCurrentSession;
            await VerifyEnvelopeAsync(token);
            await VerifySchemasAsync(name, token);
            await VerifyBoundariesAsync(token);
            await VerifyTruncationAsync(name, token);
            await CheckDisconnectAsync(name, IpcProtocol.MaximumFrameLength + 1, token);
            await CheckDisconnectAsync(name, 0, token);
            await CheckDisconnectAsync(name, -1, token);
            var stalled = new Task[Lanes];
            for (var i = 0; i < stalled.Length; i++)
            {
                stalled[i] = CheckDisconnectAsync(name, 1, token);
            }

            await Task.WhenAll(stalled);
            var status = await IpcClient.SendAsync(new(1, "recovered", StatusTopic, []), token);
            if (status.Status != "ok")
            {
                throw new InvalidDataException("The packaged listener did not recover.");
            }

            await Console.Out.WriteLineAsync("Verified packaged command limits, malformed schemas, invalid frame lengths and eight incomplete exchanges.").ConfigureAwait(false);
            await Console.Out.WriteLineAsync("Verified exact envelope boundaries and recovery after truncated headers and payloads.").ConfigureAwait(false);
        }

        /// <summary>Distinguishes local validation from rejection by the host catalogue.</summary>
        /// <param name="expect">Packaged client assertion.</param>
        internal static void Rejections(Action<int, string, string, string[]> expect)
        {
            const int ExcessPage = 49;
            const int ExcessId = 33;
            const string Error = "error";
            const string SettingsPage = "settings-page";
            foreach (var topic in new[] { "folder", Panel, SettingsPage, "tool" })
            {
                expect(1, Error, "unsupported", [topic, topic == SettingsPage ? "folder-options" : "display"]);
                expect(UsageError, Error, InvalidUsage, [topic]);
                expect(UsageError, Error, InvalidUsage, [topic, string.Empty]);
                foreach (var id in new[] { "bad--id", "-leading", "trailing-", "Uppercase", "id1", "a_b", "a.b", "café" })
                {
                    expect(UsageError, Error, InvalidUsage, [topic, id]);
                }

                expect(UsageError, Error, InvalidUsage, [topic, "display", Extra]);
                expect(UsageError, Error, InvalidUsage, [topic, @"C:\Windows"]);
                expect(UsageError, Error, InvalidUsage, [topic, new string('a', topic == SettingsPage ? ExcessPage : ExcessId)]);
                expect(0, "ok", "alongside", [StatusTopic]);
            }
        }

        /// <summary>Checks saved plan rows before and after restarting the shell.</summary>
        /// <param name="plans">Plan file.</param>
        /// <param name="restart">Whether to expect the additional row.</param>
        /// <exception cref="InvalidDataException">Persisted rows differ.</exception>
        internal static void VerifyPlans(string plans, bool restart)
        {
            const int TimerIndex = 2;
            using var document = JsonDocument.Parse(File.ReadAllBytes(plans));
            var rows = document.RootElement;
            const int InitialCount = 3;
            const int FinalCount = 4;
            if (rows.GetArrayLength() != (restart ? FinalCount : InitialCount)
                || rows[0].GetProperty(Title).GetString() != "Review notes" || rows[0].GetProperty(Kind).GetInt32() != 0
                || rows[1].GetProperty(Title).GetString() != "Planning" || rows[1].GetProperty(Kind).GetInt32() != 1
                || rows[1].GetProperty("DueAt").GetDateTimeOffset() != new DateTimeOffset(2099, 1, 1, 12, 0, 0, TimeSpan.Zero)
                || (restart && rows[InitialCount].GetProperty(Title).GetString() != "Reloaded"))
            {
                throw new InvalidDataException("Unexpected persisted plans.");
            }

            VerifyTimer(rows[TimerIndex]);
        }

        /// <summary>Bypasses client topic checks and distinguishes framing, revision and dispatch failures.</summary>
        /// <param name="token">Shared probe deadline.</param>
        /// <returns>Completion after all direct requests are rejected.</returns>
        private static async Task VerifyEnvelopeAsync(CancellationToken token)
        {
            const int UnsupportedVersion = 2;
            const int ExcessiveArguments = 129;
            const int ExcessiveCommand = 65;
            const int ExcessiveText = 8_193;
            const string Invalid = "invalid_request";
            const string Unsupported = "unsupported";
            var excess = new string[ExcessiveArguments];
            Array.Fill(excess, "ignored");
            await RejectAsync(new(1, "excess", "todo", excess), Invalid, token);
            await RejectAsync(new(UnsupportedVersion, "version", StatusTopic, []), Invalid, token);
            await RejectAsync(new(1, "topic", new('x', ExcessiveCommand), []), Invalid, token);
            await RejectAsync(new(1, "text", "todo", [new('x', ExcessiveText)]), Invalid, token);
            await RejectAsync(new(1, "missing", StatusTopic, null!), Invalid, token);
            await RejectAsync(new(1, "element", StatusTopic, [null!]), Invalid, token);
            await RejectAsync(new(1, "revision", "todo", ["Conditional"], 1), "unsupported_revision", token);
            await RejectAsync(new(1, "unknown", "unknown-topic", []), Unsupported, token);
            await RejectAsync(new(1, "unexpected", StatusTopic, [Extra]), Unsupported, token);
        }

        /// <summary>Distinguishes accepted envelope limits from stricter command validation.</summary>
        /// <param name="token">Shared probe deadline.</param>
        /// <returns>Completion after all boundary replies have been checked.</returns>
        /// <exception cref="InvalidDataException">A maximum length identifier failed correlation or dispatch.</exception>
        private static async Task VerifyBoundariesAsync(CancellationToken token)
        {
            const int IdentifierLimit = 128;
            const int CommandLimit = 64;
            const int TextLimit = 8_192;
            const string Invalid = "invalid_request";
            const string Unsupported = "unsupported";
            var status = new IpcRequest(1, new('r', IdentifierLimit), StatusTopic, []);
            var reply = await IpcClient.SendAsync(status, token);
            if (reply.Status != "ok")
            {
                throw new InvalidDataException("Maximum length request ID was rejected.");
            }

            await RejectAsync(status with { RequestId = new('r', IdentifierLimit + 1) }, Invalid, token);
            await RejectAsync(status with { RequestId = " " }, Invalid, token);
            await RejectAsync(status with { Command = " " }, Invalid, token);
            await RejectAsync(status with { Command = new('x', CommandLimit) }, Unsupported, token);
            await RejectAsync(status with { Arguments = [new('x', TextLimit)] }, Unsupported, token);
            await RejectAsync(status with { Arguments = [.. Enumerable.Repeat(Extra, ArgumentLimit)] }, Unsupported, token);
        }

        /// <summary>Abandons a partial header and a partial payload without completing either command.</summary>
        /// <param name="name">Current session endpoint.</param>
        /// <param name="token">Shared probe deadline.</param>
        /// <returns>Completion after both clients disconnect.</returns>
        private static async Task VerifyTruncationAsync(string name, CancellationToken token)
        {
            const byte DeclaredLength = 2;
            byte[][] fragments = [[1], [DeclaredLength, 0, 0, 0, (byte)'{']];
            foreach (var fragment in fragments)
            {
                await using var pipe = new NamedPipeClientStream(
                    ".",
                    name,
                    PipeDirection.InOut,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly,
                    System.Security.Principal.TokenImpersonationLevel.Identification);
                await pipe.ConnectAsync(token);
                await pipe.WriteAsync(fragment, token);
            }
        }

        /// <summary>Requires a correlated error without a successful result.</summary>
        /// <param name="request">Direct test request.</param>
        /// <param name="code">Expected failure code.</param>
        /// <param name="token">Shared probe deadline.</param>
        /// <returns>Completion after verifying the reply.</returns>
        /// <exception cref="InvalidDataException">The host did not reject the request as expected.</exception>
        private static async Task RejectAsync(IpcRequest request, string code, CancellationToken token)
        {
            var reply = await IpcClient.SendAsync(request, token);
            if (reply.Status != "error" || reply.Error?.Code != code || reply.Result is not null)
            {
                throw new InvalidDataException($"Expected {code} for {request.RequestId}, received {reply.Status} {reply.Error?.Code}.");
            }
        }

        /// <summary>Checks saved timer details.</summary>
        /// <param name="timer">Timer row.</param>
        /// <exception cref="InvalidDataException">Unexpected timer.</exception>
        private static void VerifyTimer(JsonElement timer)
        {
            const int TimerKind = 2;
            if (timer.GetProperty(Title).GetString() != "Break" || timer.GetProperty(Kind).GetInt32() != TimerKind
                || timer.GetProperty("Duration").GetString() != "00:15:00")
            {
                throw new InvalidDataException("Unexpected persisted timer.");
            }
        }

        /// <summary>Checks that the server closes invalid frames and expires incomplete requests.</summary>
        /// <param name="name">Current logon endpoint.</param>
        /// <param name="length">Declared frame length with no following payload.</param>
        /// <param name="token">Overall probe deadline.</param>
        /// <returns>Completion on disconnect.</returns>
        /// <exception cref="InvalidDataException">Unexpected payload or deadline.</exception>
        private static async Task CheckDisconnectAsync(string name, int length, CancellationToken token)
        {
            const int MinimumSeconds = 4;
            const int MaximumSeconds = 10;
            await using var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous, System.Security.Principal.TokenImpersonationLevel.Identification);
            await pipe.ConnectAsync(token);
            var start = Stopwatch.GetTimestamp();
            await pipe.WriteAsync(BitConverter.GetBytes(length), token);
            var count = await pipe.ReadAsync(new byte[1], token);
            var elapsed = Stopwatch.GetElapsedTime(start).TotalSeconds;
            if (count != 0 || elapsed > MaximumSeconds || (length == 1 ? elapsed < MinimumSeconds : elapsed >= MinimumSeconds))
            {
                throw new InvalidDataException($"Unexpected disconnect for frame length {length} after {elapsed:F2}s.");
            }
        }

        /// <summary>Verifies that malformed objects close only their own connection.</summary>
        /// <param name="name">Current session endpoint.</param>
        /// <param name="token">Shared transport deadline.</param>
        /// <returns>Completion after each rejected client disconnects.</returns>
        /// <exception cref="InvalidDataException">The host replied to malformed input.</exception>
        private static async Task VerifySchemasAsync(string name, CancellationToken token)
        {
            string[] invalid =
            [
                """{"version":1,"requestId":"a","command":"status","command":"status","arguments":[]}""",
                """{"version":1,"requestId":"a","request\u0049d":"b","command":"status","arguments":[]}""",
                """{"version":1,"requestId":"a","command":"status","arguments":[],"extra":true}""",
                """{"version":1,"requestId":"a","command":"status","arguments":{}}""",
                """{"version":2147483648,"requestId":"a","command":"status","arguments":[]}""",
                """{"version":1,"requestId":"a","command":"status","arguments":[]}{}""",
            ];
            foreach (var json in invalid)
            {
                await using var pipe = new NamedPipeClientStream(
                    ".",
                    name,
                    PipeDirection.InOut,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly,
                    System.Security.Principal.TokenImpersonationLevel.Identification);
                await pipe.ConnectAsync(token);
                var bytes = System.Text.Encoding.UTF8.GetBytes(json);
                await pipe.WriteAsync(BitConverter.GetBytes(bytes.Length), token);
                await pipe.WriteAsync(bytes, token);
                if (await pipe.ReadAsync(bytes.AsMemory(0, 1), token) != 0)
                {
                    throw new InvalidDataException($"Unexpected reply to malformed schema {json}.");
                }
            }
        }
    }
}
