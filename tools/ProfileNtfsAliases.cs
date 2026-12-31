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

// Model a filtered directory with real, single-name NTFS files. No directory attributes are changed.
const int Prefix = 2;

const int Samples = 64;

const int Runs = 64;

const int BlockSize = 65_536;

const int Position = 100;

var log = Console.Out;

var directory = Path.GetFullPath("src/VeyloraRx");

var drive = directory[0];

var root = NtfsAccess.ResolveDirectory(drive, @"\") ?? throw new IOException();

var parent = NtfsAccess.ResolveDirectory(drive, directory[Prefix..] + @"\") ?? throw new IOException();

var block = new byte[BlockSize];

BinaryPrimitives.WriteInt64LittleEndian(block, 1);

var size = sizeof(long);

Append(parent.Reference, root.Reference, FileAttributes.Hidden | FileAttributes.Directory);

var files = Directory.GetFiles(directory, "*.cs");

Array.Sort(files, StringComparer.Ordinal);

foreach (var file in files.AsSpan(0, Samples))
{
    var item = NtfsAccess.Resolve(drive, file.AsSpan(Prefix)) ?? throw new IOException();
    Append(item.Reference, parent.Reference, FileAttributes.Normal);
}

var index = new NtfsIndex(new NtfsFeed(Read), root.Reference);

_ = index.Refresh(CancellationToken.None);

Measure(1);

Measure(Runs);

void Measure(int passes)
{
    var before = GC.GetAllocatedBytesForCurrentThread();
    var start = Stopwatch.GetTimestamp();
    for (var i = 0; i < passes; i++)
    {
        var image = index.BuildImage(drive, root.Serial, static _ => throw new InvalidDataException(), CancellationToken.None);
        if (image.Pages.Length != 0)
        {
            throw new InvalidDataException();
        }
    }

    var elapsed = Stopwatch.GetElapsedTime(start);
    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
    log.WriteLine($"{passes} generations of {Samples} rejected primaries, {elapsed.TotalMicroseconds / (Samples * passes):F2} us/file, {allocated / passes} managed bytes/generation.");
}

int Read(uint code, ReadOnlySpan<byte> input, Span<byte> output)
{
    const uint Query = 0x900F4;
    const int Header = 32;
    const int Next = 16;
    if (code == Query)
    {
        output[..Header].Clear();
        BinaryPrimitives.WriteInt64LittleEndian(output, 1);
        BinaryPrimitives.WriteInt64LittleEndian(output[Next..], Position);
        return Header;
    }

    if (BinaryPrimitives.ReadInt64LittleEndian(input) != 0)
    {
        return 0;
    }

    block.AsSpan(0, size).CopyTo(output);
    return size;
}

void Append(ulong id, ulong owner, FileAttributes attributes)
{
    const int Record = 80;
    const int Version = 2;
    const int Reference = 8;
    const int Parent = 16;
    const int Sequence = 24;
    const int Flags = 52;
    const int Length = 56;
    const int Offset = 58;
    const int Name = 60;
    var record = block.AsSpan(size, Record);
    BinaryPrimitives.WriteInt32LittleEndian(record, Record);
    BinaryPrimitives.WriteInt16LittleEndian(record[sizeof(int)..], Version);
    BinaryPrimitives.WriteUInt64LittleEndian(record[Reference..], id);
    BinaryPrimitives.WriteUInt64LittleEndian(record[Parent..], owner);
    BinaryPrimitives.WriteInt64LittleEndian(record[Sequence..], 1);
    BinaryPrimitives.WriteInt32LittleEndian(record[Flags..], (int)attributes);
    BinaryPrimitives.WriteInt16LittleEndian(record[Length..], Record - Name);
    BinaryPrimitives.WriteInt16LittleEndian(record[Offset..], Name);
    _ = size.TryFormat(MemoryMarshal.Cast<byte, char>(record[Name..]), out _, "D10", System.Globalization.CultureInfo.InvariantCulture);
    size += Record;
}
