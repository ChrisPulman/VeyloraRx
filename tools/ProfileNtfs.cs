// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:project ../src/VeyloraRx.Ntfs/VeyloraRx.Ntfs.csproj
#:property TargetFramework=net11.0-windows
#:property PublishAot=true

using System.Diagnostics;
using VeyloraRx.Ntfs;

const int DrivePrefix = 2;

const int Iterations = 4_096;

var log = Console.Out;

var directory = Environment.SystemDirectory;

var drive = directory[0];

var parent = $@"{directory[DrivePrefix..]}\";

if (NtfsAccess.ResolveDirectory(drive, parent) is not { } expected)
{
    log.WriteLine("System directory identity unavailable.");
    return 1;
}

var entries = new (string Name, ulong Reference)[NtfsAccess.BatchSize];

var paths = new string[entries.Length];

var count = 0;

foreach (var path in Directory.EnumerateFiles(directory, "*.dll"))
{
    var name = path[DrivePrefix..];
    if (NtfsAccess.Resolve(drive, name) is not { } file)
    {
        continue;
    }

    paths[count] = name;
    entries[count] = (Path.GetFileName(path), file.Reference);
    count++;
    if (count == entries.Length)
    {
        break;
    }
}

if (count != entries.Length || NtfsAccess.VerifyBatch(drive, parent, expected, entries, CancellationToken.None) != ulong.MaxValue)
{
    log.WriteLine("Cannot verify a complete sibling set.");
    return 1;
}

var start = Stopwatch.GetTimestamp();

var before = GC.GetAllocatedBytesForCurrentThread();

for (var index = 0; index < Iterations; index++)
{
    var slot = index % entries.Length;
    if (NtfsAccess.Resolve(drive, paths[slot]) is { } actual && actual.Equals((expected.Serial, entries[slot].Reference)))
    {
        continue;
    }

    log.WriteLine("File identity changed.");
    return 1;
}

var singleBytes = GC.GetAllocatedBytesForCurrentThread() - before;

var single = Stopwatch.GetElapsedTime(start);

start = Stopwatch.GetTimestamp();

before = GC.GetAllocatedBytesForCurrentThread();

for (var index = 0; index < Iterations; index += entries.Length)
{
    if (NtfsAccess.VerifyBatch(drive, parent, expected, entries, CancellationToken.None) == ulong.MaxValue)
    {
        continue;
    }

    log.WriteLine("Sibling set changed.");
    return 1;
}

var batchBytes = GC.GetAllocatedBytesForCurrentThread() - before;

var batch = Stopwatch.GetElapsedTime(start);

log.WriteLine($"{Iterations} lookups across {entries.Length} siblings. Individual {single.TotalMicroseconds / Iterations:F2} us/file, {singleBytes} thread bytes.");

log.WriteLine($"Batch {batch.TotalMicroseconds / Iterations:F2} us/file, {batchBytes} thread bytes. Ratio {single / batch:F2}x.");

return 0;
