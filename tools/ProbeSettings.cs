// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:project ../src/VeyloraRx.Settings/VeyloraRx.Settings.csproj
#:property TargetFramework=net11.0-windows
#:property PublishAot=true

using System.Diagnostics;
using System.Runtime.CompilerServices;
using VeyloraRx.Settings;

if (RuntimeFeature.IsDynamicCodeSupported)
{
    throw new InvalidOperationException("Publish this probe with Native AOT.");
}

const int Timeout = 15_000;

const int Interrupted = 23;

const int Rejected = 19;

const string Dark = "Dark";

const string Light = "Light";

var output = Console.Out;

var coordinator = args.Length == 0;

var id = coordinator ? Guid.NewGuid() : Guid.ParseExact(args[0], "N");

var root = Path.Join(Path.GetTempPath(), $"VeyloraRx-Settings-{id:N}");

var path = Path.Join(root, "settings.json");

var store = new SettingsStore(path);

using var ready = new EventWaitHandle(false, EventResetMode.AutoReset, $@"Local\VeyloraRx.Ready.{id:N}");

using var go = new EventWaitHandle(false, EventResetMode.AutoReset, $@"Local\VeyloraRx.Go.{id:N}");

if (!coordinator)
{
    var loaded = store.Load();
    if (args[1] == "hold")
    {
        using var lease = File.OpenHandle($"{path}.lock", FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        using var staging = new FileStream(Path.Join(root, ".settings.json.interrupted.tmp"), FileMode.CreateNew, FileAccess.Write);
        staging.Write("{"u8);
        staging.Flush(true);
        _ = ready.Set();
        Require(go.WaitOne(Timeout));
        Environment.Exit(Interrupted);
    }

    _ = ready.Set();
    Require(go.WaitOne(Timeout));
    return Submit(store, loaded with { Theme = Light, DockAutoHide = !loaded.DockAutoHide });
}

output.WriteLine($"Retained isolated settings in {root}");

var initial = new UserSettings { Takeover = false };

store.Save(initial);

var original = File.ReadAllBytes(path);

using (var writer = Start(id, "hold"))
{
    Require(ready.WaitOne(Timeout));
    Require(Submit(store, initial) == Rejected);
    Require(Submit(store, initial with { Theme = Dark }) == Rejected);
    Require(File.ReadAllBytes(path).AsSpan().SequenceEqual(original));
    _ = go.Set();
    Require(writer.WaitForExit(Timeout) && writer.WaitForExitStatus().ExitCode == Interrupted);
}

store.Save(initial with { ShowClock = false });

Require(File.ReadAllBytes($"{path}.bak").AsSpan().SequenceEqual(original));

var beforeChild = File.ReadAllBytes(path);

using (var first = Start(id, "publish"))
{
    Require(ready.WaitOne(Timeout));
    _ = go.Set();
    Require(first.WaitForExit(Timeout) && first.WaitForExitStatus().ExitCode == 0);
    Require(Submit(store, store.Current) == Rejected);
    Require(Submit(store, initial) == Rejected);
    Require(File.ReadAllBytes($"{path}.bak").AsSpan().SequenceEqual(beforeChild));
    var observed = store.Reload();
    Require(observed.Theme == Light && observed.DockAutoHide && !observed.ShowClock);
}

var previous = File.ReadAllBytes(path);

using (var competitor = Start(id, "race"))
{
    Require(ready.WaitOne(Timeout));
    var current = store.Load();
    _ = go.Set();
    var local = Submit(store, current with { Theme = Dark });
    Require(competitor.WaitForExit(Timeout));
    var remote = competitor.WaitForExitStatus().ExitCode;
    Require((local, remote) is (0, Rejected) or (Rejected, 0));
    Require(store.Reload().Theme == (local == 0 ? Dark : Light));
    Require(store.Current.DockAutoHide == (local == 0));
    Require(File.ReadAllBytes($"{path}.bak").AsSpan().SequenceEqual(previous));
    Require(!store.Current.Takeover && !store.Current.ShowClock);
    output.WriteLine($"PASS interrupted writer, stale staging file, child-first publication, competing saves, exact backup. Winner {store.Current.Theme}.");
}

const int Repeats = 100;

var replay = store.Reload();

var backup = File.ReadAllBytes($"{path}.bak");

store.Save(replay);

var allocated = GC.GetAllocatedBytesForCurrentThread();

var started = Stopwatch.GetTimestamp();

for (var iteration = 0; iteration < Repeats; iteration++)
{
    store.Save(replay);
}

var elapsed = Stopwatch.GetElapsedTime(started);

var bytes = GC.GetAllocatedBytesForCurrentThread() - allocated;

output.WriteLine($"{Repeats} identical saves: {elapsed.TotalMilliseconds:F2} ms, {bytes / Repeats} allocated bytes/save.");

Require(File.ReadAllBytes($"{path}.bak").AsSpan().SequenceEqual(backup));

output.WriteLine("PASS repeated saves preserved the distinct backup.");

return 0;

static Process Start(Guid id, string mode)
{
    var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, CreateNoWindow = true };
    start.ArgumentList.Add(id.ToString("N"));
    start.ArgumentList.Add(mode);
    return Process.Start(start)!;
}

static int Submit(SettingsStore store, UserSettings settings)
{
    try
    {
        store.Save(settings);
        return 0;
    }
    catch (SettingsConflictException)
    {
        return Rejected;
    }
    catch (IOException error) when (error.InnerException is IOException)
    {
        return Rejected;
    }
}

static void Require(bool condition)
{
    if (!condition)
    {
        throw new InvalidOperationException("Settings writer verification failed.");
    }
}
