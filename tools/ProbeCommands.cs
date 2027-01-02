// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Text.Json;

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

const string Title = "Title";

const string Todo = "todo";

const string Kind = "Kind";

const string Alongside = "alongside";

const string Success = "ok";

const int UsageError = 2;

const int TimerIndex = 2;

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
        }
        else
        {
            // Force a fresh write from the reloaded plan book to prove the old rows survived startup.
            Expect(0, Success, Todo, Todo, "Reloaded");
        }

        Expect(0, Success, "Windows11Dark", Theme);
        Expect(0, Success, "Compact", Layout);
        Expect(0, Success, "Primary", Displays);
        VerifyPlans(restart);
        Expect(0, Success, "reveal", "reveal");
        Expect(0, Success, "revealed", Status);
        Expect(0, Success, "resume", "resume");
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
        Expect(UsageError, Error, "invalid_usage", topic, "extra", "value");
    }

    Expect(1, Error, Unsupported, Appointment, "Undated");
    Expect(1, Error, Unsupported, Appointment, "Invalid", "tomorrow", "25:00");
    Expect(1, Error, Unsupported, Todo, "Wrong", "tomorrow", "12:00");
    Expect(1, Error, Unsupported, Countdown, "0", BreakTitle);
    Expect(1, Error, Unsupported, "panel", "missing-destination");
    Expect(UsageError, Error, "invalid_usage", "files", "window", "extra");
    if (!savedSettings.AsSpan().SequenceEqual(File.ReadAllBytes(settings)) || !savedPlans.AsSpan().SequenceEqual(File.ReadAllBytes(plans)))
    {
        throw new InvalidDataException("A rejected command modified persisted state.");
    }
}

void VerifyPlans(bool restart)
{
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

static void VerifyTimer(JsonElement timer)
{
    const int TimerKind = 2;
    if (timer.GetProperty(Title).GetString() != BreakTitle || timer.GetProperty(Kind).GetInt32() != TimerKind
        || timer.GetProperty("Duration").GetString() != "00:15:00")
    {
        throw new InvalidDataException("Unexpected persisted timer.");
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
