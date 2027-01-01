// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:project ../src/VeyloraRx.Search/VeyloraRx.Search.csproj
#:property TargetFramework=net11.0-windows
#:property PublishAot=true

using System.Diagnostics;
using System.Runtime.CompilerServices;
using VeyloraRx.Search;

const int PageSize = 2048;

const int Pages = 96;

const int Samples = 21;

const int Limit = 24;

const string Root = @"C:\synthetic\";

string[] words = ["invoice", "invoice-line", "project", "notes", "presentation", "archive", "library", "release", "report", "production", "settings", "desktop", "temp", "config", "backup", "package"];

string[] suffixes = ["pdf", "xlsx", "txt", "cs", "xml", "png", "json", "md"];

const uint Multiplier = 2_654_435_761;

const int DirectorySize = 32;

var names = new string[Pages * PageSize];

for (var i = 0; i < names.Length; i++)
{
    var value = unchecked((uint)i * Multiplier);
    names[i] = $@"{Root}{i / DirectorySize}\{words[value % words.Length]}-{i:D6}-{value:x8}.{suffixes[(value / words.Length) % suffixes.Length]}";
}

var pages = new DrivePage[Pages];

var buffers = new byte[Pages][];

for (var i = 0; i < Pages; i++)
{
    buffers[i] = DrivePage.Create(new ArraySegment<string>(names, i * PageSize, PageSize)).Data;
}

Log($"Names {names.Length}, native {!RuntimeFeature.IsDynamicCodeSupported}");

Measure("load", () =>
{
    for (var i = 0; i < pages.Length; i++)
    {
        pages[i] = DrivePage.Load(buffers[i], Root);
    }
});

var matches = new List<string>(Limit);

string[] queries =
[
    "no-such-xyz", "xyz", "000", "006588", "005679", "100098", "123456", "018888", "0000000", "invoice-05",
    "pr", "q", "zz", "qx", "z9", "øx", "𐐀", ".txt", "release", "ffdda", "0c3e", "é",
];

foreach (var query in queries)
{
    var expected = new List<string>();
    foreach (var path in names)
    {
        if (!Path.GetFileName(path.AsSpan()).Contains(query, StringComparison.OrdinalIgnoreCase))
        {
            continue;
        }

        expected.Add(path);
        if (expected.Count == Limit)
        {
            break;
        }
    }

    Measure(query, () =>
    {
        matches.Clear();
        foreach (var page in pages)
        {
            page.Search(query, matches, Limit);
            if (matches.Count == Limit)
            {
                break;
            }
        }
    });

    if (!matches.SequenceEqual(expected))
    {
        throw new InvalidDataException(query);
    }
}

static void Measure(string label, Action action)
{
    var times = new double[Samples];
    action();
    action();
    var start = GC.GetAllocatedBytesForCurrentThread();
    for (var i = 0; i < Samples; i++)
    {
        var before = Stopwatch.GetTimestamp();
        action();
        times[i] = Stopwatch.GetElapsedTime(before).TotalMicroseconds;
    }

    var bytes = (GC.GetAllocatedBytesForCurrentThread() - start) / Samples;
    Array.Sort(times);
    const int Median = Samples >> 1;
    Log($"{label} {times[Median]:F1} us median {bytes} B");
}

static void Log(string message)
{
    var output = Console.Out;
    output.WriteLine(message);
    output.Flush();
}
