// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:project ../src/VeyloraRx.Ntfs/VeyloraRx.Ntfs.csproj
#:property TargetFramework=net11.0-windows
#:property PublishAot=true

using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.InteropServices;
using VeyloraRx.Ntfs;

const int Files = 250_000;

const int Updates = 10_000;

const int Passes = 1_000;

const long First = 100;

const ulong Root = 5;

var log = Console.Out;

var high = First;

var scans = 0;

var reads = 0;

var interrupted = 0L;

var firstRetry = 0L;

using var stop = new CancellationTokenSource();

var index = new NtfsIndex(new NtfsFeed(Read), Root);

var start = Stopwatch.GetTimestamp();

var before = GC.GetAllocatedBytesForCurrentThread();

_ = index.Refresh(CancellationToken.None);

var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

var baseline = Stopwatch.GetElapsedTime(start);

high += Updates;

start = Stopwatch.GetTimestamp();

before = GC.GetAllocatedBytesForCurrentThread();

var position = index.Refresh(CancellationToken.None);

var replayAllocated = GC.GetAllocatedBytesForCurrentThread() - before;

var replay = Stopwatch.GetElapsedTime(start);

start = Stopwatch.GetTimestamp();

before = GC.GetAllocatedBytesForCurrentThread();

for (var i = 0; i < Passes; i++)
{
    if (index.Refresh(CancellationToken.None) != position)
    {
        return 1;
    }
}

var idleAllocated = GC.GetAllocatedBytesForCurrentThread() - before;

var idle = Stopwatch.GetElapsedTime(start);

log.WriteLine($"Synthetic MFT {Files} records in {baseline.TotalMilliseconds:F2} ms, {allocated} allocated thread bytes.");

log.WriteLine($"Synthetic journal {Updates} same-name writes in {replay.TotalMilliseconds:F2} ms, {replayAllocated} allocated thread bytes.");

log.WriteLine($"Synthetic journal {Passes} unchanged checks in {idle.TotalMilliseconds:F2} ms, {idleAllocated} allocated thread bytes.");

if (position.Next != high)
{
    return 1;
}

const int InterruptRead = 3;

interrupted = high;

high += Updates;

reads = 0;

try
{
    _ = index.Refresh(stop.Token);
    return 1;
}
catch (OperationCanceledException) when (stop.IsCancellationRequested)
{
    log.WriteLine($"Interrupted native journal read {reads} at {interrupted}.");
}

start = Stopwatch.GetTimestamp();

before = GC.GetAllocatedBytesForCurrentThread();

var resumed = index.Refresh(CancellationToken.None);

var resumedBytes = GC.GetAllocatedBytesForCurrentThread() - before;

var duration = Stopwatch.GetElapsedTime(start);

log.WriteLine($"Retry from {firstRetry} to {resumed.Next} in {duration.TotalMilliseconds:F2} ms, {resumedBytes} allocated thread bytes, {scans} total baseline scans.");

return resumed.Next == high && firstRetry == interrupted && firstRetry > position.Next && scans == 1 ? 0 : 1;

int Read(uint code, ReadOnlySpan<byte> input, Span<byte> output)
{
    const uint Query = 0x900F4;
    const uint Mft = 0x900B3;
    const int QuerySize = 32;
    const int Watermark = 16;
    const int Record = 80;
    const int Prefix = sizeof(long);
    if (code == Query)
    {
        output[..QuerySize].Clear();
        BinaryPrimitives.WriteInt64LittleEndian(output, 1);
        BinaryPrimitives.WriteInt64LittleEndian(output[Watermark..], high);
        return QuerySize;
    }

    var cursor = BinaryPrimitives.ReadInt64LittleEndian(input);
    Observe(code == Mft, cursor);
    var end = code == Mft ? Files : high;
    if (cursor >= end)
    {
        return 0;
    }

    var size = Prefix;
    while (cursor < end && size + Record <= output.Length)
    {
        var number = code == Mft ? cursor : cursor - First;
        Fill(output.Slice(size, Record), number, code == Mft ? 1 : cursor);
        cursor++;
        size += Record;
    }

    BinaryPrimitives.WriteInt64LittleEndian(output, cursor);
    return size;
}

void Observe(bool baselineRead, long cursor)
{
    if (baselineRead && cursor == 0)
    {
        scans++;
    }

    if (baselineRead || interrupted == 0)
    {
        return;
    }

    reads++;
    if (reads == InterruptRead)
    {
        interrupted = cursor;
        stop.Cancel();
    }
    else if (reads == InterruptRead + 1)
    {
        firstRetry = cursor;
    }
}

static void Fill(Span<byte> record, long number, long usn)
{
    const int Version = 2;
    const int Reference = 8;
    const int Parent = 16;
    const int Sequence = 24;
    const int Reason = 40;
    const int Length = 56;
    const int Offset = 58;
    const int Data = 60;
    const int Label = 10;
    const long Slot = 1024;
    record.Clear();
    BinaryPrimitives.WriteInt32LittleEndian(record, record.Length);
    BinaryPrimitives.WriteInt16LittleEndian(record[sizeof(int)..], Version);
    BinaryPrimitives.WriteInt64LittleEndian(record[Reference..], Slot + number);
    BinaryPrimitives.WriteUInt64LittleEndian(record[Parent..], Root);
    BinaryPrimitives.WriteInt64LittleEndian(record[Sequence..], usn);
    BinaryPrimitives.WriteInt32LittleEndian(record[Reason..], 1);
    BinaryPrimitives.WriteInt16LittleEndian(record[Length..], Label * sizeof(char));
    BinaryPrimitives.WriteInt16LittleEndian(record[Offset..], Data);
    _ = number.TryFormat(MemoryMarshal.Cast<byte, char>(record[Data..]), out _, "D10", System.Globalization.CultureInfo.InvariantCulture);
}
