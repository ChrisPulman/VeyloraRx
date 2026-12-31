// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:project ../src/VeyloraRx.Search/VeyloraRx.Search.csproj
#:property TargetFramework=net11.0-windows
#:property PublishAot=true

using System.Diagnostics;
using VeyloraRx.Search;

const string Root = @"C:\";

const int PageCount = 64;

const int Entries = 2_048;

const int Passes = 7;

var folder = Directory.CreateTempSubdirectory("VeyloraRxCommit-");

var file = Path.Combine(folder.FullName, "cache.dbrx");

var pages = new DrivePage[PageCount];

var names = new string[Entries];

const ulong Step = 11_400_714_819_323_198_485UL;

for (var page = 0; page < PageCount; page++)
{
    for (var i = 0; i < Entries; i++)
    {
        names[i] = $@"C:\sample\{page}\{unchecked((ulong)((page * Entries) + i) * Step):X16}.txt";
    }

    pages[page] = DrivePage.Create(names);
}

var original = pages[^1];

names[0] = @"C:\sample\changed.txt";

var changed = DrivePage.Create(names);

var output = Console.Out;

await output.WriteLineAsync($"Fixture {folder.FullName}");

if (args is ["--cursor"])
{
    await using (var initial = await DriveCache.OpenAsync(file, CancellationToken.None))
    {
        await initial.ReplacePagesAsync(Root, pages, (1, 0), CancellationToken.None);
    }

    const int Advances = 16;
    for (var pass = 1; pass <= Advances; pass++)
    {
        var start = Stopwatch.GetTimestamp();
        var cache = await DriveCache.OpenAsync(file, CancellationToken.None);
        var opened = Stopwatch.GetElapsedTime(start);
        var allocated = GC.GetTotalAllocatedBytes(true);
        start = Stopwatch.GetTimestamp();
        await using (cache)
        {
            if (cache.ReadGeneration(Root).Cursor != (1, pass - 1))
            {
                throw new InvalidDataException("Previous cursor missing.");
            }

            await cache.ReplacePagesAsync(Root, pages, (1, pass), CancellationToken.None);
        }

        var elapsed = Stopwatch.GetElapsedTime(start);
        var delta = GC.GetTotalAllocatedBytes(true) - allocated;
        await output.WriteLineAsync($"Cursor {pass} open {opened.TotalMilliseconds:F2} ms commit-close {elapsed.TotalMilliseconds:F2} ms {delta} B total {Bytes(folder)} B");
    }

    await using var final = await DriveCache.OpenAsync(file, CancellationToken.None);
    if (final.ReadGeneration(Root).Cursor != (1, Advances))
    {
        throw new InvalidDataException("Final cursor missing.");
    }

    return;
}

await using (var cache = await DriveCache.OpenAsync(file, CancellationToken.None))
{
    await cache.ReplacePagesAsync(Root, pages, (1, 0), CancellationToken.None);
    for (var pass = 0; pass <= Passes; pass++)
    {
        pages[^1] = (pass & 1) == 0 ? changed : original;
        var before = Bytes(folder);
        var allocated = GC.GetTotalAllocatedBytes(true);
        var start = Stopwatch.GetTimestamp();
        await cache.ReplacePagesAsync(Root, pages, (1, pass + 1), CancellationToken.None);
        var elapsed = Stopwatch.GetElapsedTime(start);
        var delta = GC.GetTotalAllocatedBytes(true) - allocated;
        await output.WriteLineAsync($"Pass {pass} {elapsed.TotalMilliseconds:F2} ms, {delta} allocated, {Bytes(folder) - before} file growth");
    }
}

const int Reopens = 8;

for (var pass = 0; pass < Reopens; pass++)
{
    var timer = new Stopwatch();
    var before = GC.GetTotalAllocatedBytes(true);
    timer.Start();
    await using var reader = await DriveCache.OpenAsync(file, CancellationToken.None);
    var open = timer.Elapsed;
    var opened = GC.GetTotalAllocatedBytes(true);
    timer.Restart();
    var result = reader.ReadGeneration(Root);
    var read = timer.Elapsed;
    var fetched = GC.GetTotalAllocatedBytes(true);
    timer.Restart();
    var count = 0;
    foreach (var data in result.Pages)
    {
        count += DrivePage.Load(data, Root).Count;
    }

    var decode = timer.Elapsed;
    var decoded = GC.GetTotalAllocatedBytes(true);
    if (result.Cursor != (1, Passes + 1) || count != PageCount * Entries || !result.Pages[^1].AsSpan().SequenceEqual(original.Data))
    {
        throw new InvalidDataException("Reopened generation mismatch.");
    }

    await output.WriteLineAsync(
        $"Read {pass} open {open.TotalMilliseconds:F3} ms {opened - before} B lookup {read.TotalMilliseconds:F3} ms {fetched - opened} B "
        + $"validate {decode.TotalMilliseconds:F3} ms {decoded - fetched} B");
}

static long Bytes(DirectoryInfo directory)
{
    long size = 0;
    foreach (var item in directory.EnumerateFiles("*", SearchOption.AllDirectories))
    {
        size += item.Length;
    }

    return size;
}
