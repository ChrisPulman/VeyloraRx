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

// All native authorization uses the caller's token. Only the input record stream is simulated.
const int Width = 32;

const int Passes = 32;

const int Prefix = 2;

var system = Environment.SystemDirectory;

var drive = system[0];

var root = NtfsAccess.ResolveDirectory(drive, @"\") ?? throw new IOException("Missing directory identity.");

var directories = new Dictionary<ulong, byte[]>();

var rows = new List<byte[][]>();

var expected = new HashSet<string>(StringComparer.Ordinal);

var seen = new HashSet<ulong>();

foreach (var path in new[] { system, Path.Join(system, "drivers"), Path.Join(system, "wbem"), Environment.GetFolderPath(Environment.SpecialFolder.SystemX86) })
{
    var relative = new System.Text.StringBuilder(@"\");
    var parent = root;
    foreach (var part in path[Prefix..].Split('\\', StringSplitOptions.RemoveEmptyEntries))
    {
        _ = relative.Append(part).Append('\\');
        var child = NtfsAccess.ResolveDirectory(drive, relative.ToString()) ?? throw new IOException("Missing directory identity.");
        _ = directories.TryAdd(child.Reference, Record(child.Reference, parent.Reference, part, FileAttributes.Directory));
        parent = child;
    }

    var group = new List<byte[]>();
    foreach (var file in Directory.EnumerateFiles(path))
    {
        var name = file[Prefix..];
        if (NtfsAccess.Resolve(drive, name) is not { } fileId || !seen.Add(fileId.Reference))
        {
            continue;
        }

        _ = expected.Add(name);
        group.Add(Record(fileId.Reference, parent.Reference, Path.GetFileName(file), FileAttributes.Normal));
        if (group.Count == Width)
        {
            break;
        }
    }

    if (group.Count != Width)
    {
        throw new InvalidDataException("Insufficient distinct identities.");
    }

    // Supply a nonexistent candidate in each parent. It must never be emitted.
    group.Add(Record(ulong.MaxValue - (ulong)rows.Count, parent.Reference, "absent.fixture", FileAttributes.Normal));
    rows.Add([.. group]);
}

var records = new List<byte[]>();

var log = Console.Out;

foreach (var interleaved in new[] { false, true })
{
    records.Clear();
    records.AddRange(directories.Values);
    for (var i = 0; i < rows.Count * (Width + 1); i++)
    {
        records.Add(interleaved ? rows[i % rows.Count][i / rows.Count] : rows[i / (Width + 1)][i % (Width + 1)]);
    }

    var index = new NtfsIndex(new NtfsFeed(Read), root.Reference);
    _ = index.Refresh(default);
    var actual = new List<string>();
    _ = index.VisitVerified(drive, root.Serial, (folder, name) => actual.Add(string.Concat(folder, name)), default);
    if (actual.Count != expected.Count || !expected.SetEquals(actual))
    {
        throw new InvalidDataException("Authorization results differ.");
    }

    var count = 0;
    Action<ReadOnlySpan<char>, string> observe = (_, _) => count++;
    _ = index.VisitVerified(drive, root.Serial, observe, default);
    count = 0;
    var start = Stopwatch.GetTimestamp();
    var before = GC.GetAllocatedBytesForCurrentThread();
    for (var pass = 0; pass < Passes; pass++)
    {
        _ = index.VisitVerified(drive, root.Serial, observe, default);
    }

    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
    var elapsed = Stopwatch.GetElapsedTime(start);
    if (count != Passes * expected.Count)
    {
        throw new InvalidDataException("Authorization changed during timing.");
    }

    log.WriteLine($"Interleaved={interleaved}, verified={count}, elapsed={elapsed.TotalMilliseconds:F2} ms, thread bytes={allocated}");
}

int Read(uint code, ReadOnlySpan<byte> input, Span<byte> output)
{
    const uint Query = 0x900F4;
    const uint Mft = 0x900B3;
    const int Header = 32;
    const int Watermark = 16;
    const long End = 100;
    if (code == Query)
    {
        output[..Header].Clear();
        BinaryPrimitives.WriteInt64LittleEndian(output, 1);
        BinaryPrimitives.WriteInt64LittleEndian(output[Watermark..], End);
        return Header;
    }

    var cursor = (int)BinaryPrimitives.ReadInt64LittleEndian(input);
    if (code != Mft || cursor >= records.Count)
    {
        return 0;
    }

    var offset = sizeof(long);
    while (cursor < records.Count && records[cursor].Length <= output.Length - offset)
    {
        var record = records[cursor];
        cursor++;
        record.CopyTo(output[offset..]);
        offset += record.Length;
    }

    BinaryPrimitives.WriteInt64LittleEndian(output, cursor);
    return offset;
}

static byte[] Record(ulong file, ulong parent, string name, FileAttributes attributes)
{
    const int Header = 60;
    const int Alignment = 8;
    const int Version = 2;
    const int Reference = 8;
    const int Parent = 16;
    const int Sequence = 24;
    const int Attributes = 52;
    const int Length = 56;
    const int Offset = 58;
    var bytes = MemoryMarshal.AsBytes(name.AsSpan());
    var data = new byte[(Header + bytes.Length + Alignment - 1) & -Alignment];
    BinaryPrimitives.WriteInt32LittleEndian(data, data.Length);
    BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(sizeof(int)), Version);
    BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(Reference), file);
    BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(Parent), parent);
    BinaryPrimitives.WriteInt64LittleEndian(data.AsSpan(Sequence), 1);
    BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(Attributes), (int)attributes);
    BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(Length), (short)bytes.Length);
    BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(Offset), Header);
    bytes.CopyTo(data.AsSpan(Header));
    return data;
}
