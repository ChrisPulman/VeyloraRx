// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.InteropServices;
using VeyloraRx.Ntfs;

namespace VeyloraRx.Ntfs.Tests;

/// <summary>Feeds real binary V2 records through the production MFT and journal parsers.</summary>
[System.Diagnostics.DebuggerDisplay("Scans = {Scans}, End = {End}")]
internal sealed class NtfsTableSource
{
    /// <summary>Initial next USN.</summary>
    internal const long Start = 100;

    /// <summary>Gets records returned on a new baseline.</summary>
    internal List<byte[]> Files { get; } = [];

    /// <summary>Gets changes returned on the next replay.</summary>
    internal List<byte[]> Changes { get; } = [];

    /// <summary>Gets or sets the simulated journal generation.</summary>
    internal long Id { get; set; } = 1;

    /// <summary>Gets or sets the journal watermark.</summary>
    internal long End { get; set; } = Start;

    /// <summary>Gets or sets the oldest retained journal record.</summary>
    internal long First { get; set; }

    /// <summary>Gets or sets the callback after returning each simulated journal block.</summary>
    internal Action? AfterBlock { get; set; }

    /// <summary>Gets or sets a callback during the journal position read.</summary>
    internal Action? DuringQuery { get; set; }

    /// <summary>Gets the number of complete baseline requests.</summary>
    internal int Scans { get; private set; }

    /// <summary>Gets the feed bound to this source.</summary>
    internal NtfsFeed Feed => new(Read);

    /// <summary>Constructs one aligned USN_RECORD_V2.</summary>
    /// <param name="file">Full file reference.</param>
    /// <param name="parent">Parent directory reference.</param>
    /// <param name="name">Leaf name.</param>
    /// <param name="usn">Record sequence number.</param>
    /// <param name="reason">Change flags.</param>
    /// <param name="attributes">File flags.</param>
    /// <returns>Encoded record.</returns>
    internal static byte[] Record(ulong file, ulong parent, string name, long usn = 1, uint reason = 0, FileAttributes attributes = FileAttributes.Normal)
    {
        const int Header = 60;
        const int Alignment = 8;
        const int Version = 2;
        const int Reference = 8;
        const int Parent = 16;
        const int Sequence = 24;
        const int Reason = 40;
        const int Flags = 52;
        const int Length = 56;
        const int Offset = 58;
        var bytes = name.Length * sizeof(char);
        var data = new byte[(Header + bytes + Alignment - 1) & -Alignment];
        BinaryPrimitives.WriteInt32LittleEndian(data, data.Length);
        BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(sizeof(int)), Version);
        BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(Reference), file);
        BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(Parent), parent);
        BinaryPrimitives.WriteInt64LittleEndian(data.AsSpan(Sequence), usn);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(Reason), reason);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(Flags), (uint)attributes);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(Length), (ushort)bytes);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(Offset), Header);
        MemoryMarshal.AsBytes(name.AsSpan()).CopyTo(data.AsSpan(Header));
        return data;
    }

    /// <summary>Returns a baseline block then catches up changes through the supplied watermark.</summary>
    /// <param name="control">Filesystem request.</param>
    /// <param name="input">Request buffer.</param>
    /// <param name="output">Response storage.</param>
    /// <returns>Valid byte count.</returns>
    private int Read(uint control, ReadOnlySpan<byte> input, Span<byte> output)
    {
        const uint Query = 0x900F4;
        const uint Baseline = 0x900B3;
        const int Header = 32;
        const int Next = 2;
        if (control == Query)
        {
            output[..Header].Clear();
            var fields = MemoryMarshal.Cast<byte, long>(output);
            fields[0] = Id;
            fields[1] = First;
            fields[Next] = End;
            DuringQuery?.Invoke();
            return Header;
        }

        var records = Changes;
        if (control == Baseline)
        {
            if (BinaryPrimitives.ReadInt64LittleEndian(input) != 0)
            {
                return 0;
            }

            Scans++;
            records = Files;
            End += Changes.Count;
        }

        BinaryPrimitives.WriteInt64LittleEndian(output, End);
        var size = sizeof(long);
        foreach (var record in records)
        {
            record.CopyTo(output[size..]);
            size += record.Length;
        }

        if (control != Baseline)
        {
            AfterBlock?.Invoke();
        }

        return size;
    }
}
