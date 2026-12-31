// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:project ../src/VeyloraRx.Search/VeyloraRx.Search.csproj
#:property TargetFramework=net11.0-windows
#:property PublishAot=true

using System.Diagnostics;
using VeyloraRx.Search;

const string Root = @"C:\";

const string Journal = "journal";

const string Acknowledged = "acknowledged";

const int Interrupted = 42;

const int PageCount = 32;

const int TimeoutSeconds = 60;

using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));

var token = timeout.Token;

var output = Console.Out;

var original = DrivePage.Create([@"C:\before.txt"]);

var names = new string[2_048];

const ulong Step = 11_400_714_819_323_198_485UL;

for (var i = 0; i < names.Length; i++)
{
    names[i] = $@"C:\after\{unchecked((ulong)i * Step):X16}.txt";
}

var changed = DrivePage.Create(names);

if (args is ["--writer", Journal or Acknowledged or "checkpoint"])
{
    // A writer always owns a fresh empty directory. It accepts no caller-supplied path.
    var folder = Directory.CreateTempSubdirectory("VeyloraRxRecovery-");
    await output.WriteLineAsync(folder.FullName);
    await output.FlushAsync(token);
    var path = Path.Combine(folder.FullName, "Files.dbrx");
    await using var cache = await DriveCache.OpenAsync(path, token);
    await cache.ReplacePagesAsync(Root, [original], (1, 1), token);
    var pages = new DrivePage[PageCount];
    Array.Fill(pages, changed);
    var journal = args[1] == Journal;
    using var watch = new FileSystemWatcher(folder.FullName, "*.tmp") { IncludeSubdirectories = journal, NotifyFilter = NotifyFilters.FileName };
    watch.Created += static (_, _) => Environment.Exit(Interrupted);
    watch.EnableRaisingEvents = journal;
    await cache.ReplacePagesAsync(Root, pages, (1, PageCount), token);
    if (args[1] == Acknowledged)
    {
        Environment.Exit(Interrupted);
    }

    if (!journal)
    {
        watch.EnableRaisingEvents = true;
        await cache.DisposeAsync();
    }

    // A missed event must fail the probe instead of simulating the requested interruption.
    await Task.Delay(TimeSpan.FromSeconds(TimeoutSeconds), token);
    return 1;
}

foreach (var phase in new[] { Journal, Acknowledged, "checkpoint" })
{
    var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, ArgumentList = { "--writer", phase } };
    using var child = Process.Start(start)!;
    var directory = await child.StandardOutput.ReadLineAsync(token);
    var status = await child.WaitForExitStatusAsync(token);
    if (status.ExitCode != Interrupted || directory is null)
    {
        return 1;
    }

    var staged = Directory.GetFiles(directory, "*.tmp", SearchOption.AllDirectories);
    var path = Path.Combine(directory, "Files.dbrx");
    await using var reopened = await DriveCache.OpenAsync(path, token);
    var result = reopened.ReadGeneration(Root);
    var old = result.Cursor == (1, 1);
    var expected = old ? original : changed;
    var count = old ? 1 : PageCount;
    if ((old && phase != Journal) || result.Cursor != (1, count) || result.Pages.Count != count)
    {
        throw new InvalidDataException("Cursor and generation disagree.");
    }

    foreach (var page in result.Pages)
    {
        if (!page.AsSpan().SequenceEqual(expected.Data))
        {
            throw new InvalidDataException("Mixed generation.");
        }
    }

    await output.WriteLineAsync($"{phase} recovered {count} pages, {staged.Length} staging files, fixture {directory}");
}

return 0;
