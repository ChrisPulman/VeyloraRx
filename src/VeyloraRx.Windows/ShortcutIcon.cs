// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Text;

namespace VeyloraRx.Windows;

/// <summary>Reads local shortcut metadata without shell activation or resolution.</summary>
internal static class ShortcutIcon
{
    /// <summary>Standard shell link header size.</summary>
    private const int HeaderSize = 76;

    /// <summary>Shell link flags offset.</summary>
    private const int FlagsOffset = 20;

    /// <summary>Shell link icon index offset.</summary>
    private const int IconIndexOffset = 56;

    /// <summary>Maximum metadata size.</summary>
    private const int MaximumBytes = 65_536;

    /// <summary>GUID binary size.</summary>
    private const int GuidBytes = 16;

    /// <summary>LinkInfo flag.</summary>
    private const uint LinkInfoFlag = 2;

    /// <summary>First optional string flag.</summary>
    private const uint NameFlag = 4;

    /// <summary>Icon location string flag.</summary>
    private const uint IconFlag = 64;

    /// <summary>Unicode string flag.</summary>
    private const uint UnicodeFlag = 128;

    /// <summary>Flags whose targets depend on arguments or shell resolution.</summary>
    private const uint UncertainTargetFlags = 0x02001320;

    /// <summary>LinkInfo layout sizes and offsets.</summary>
    private const int BasicInfoSize = 28;

    /// <summary>Unicode LinkInfo header size.</summary>
    private const int UnicodeInfoSize = 36;

    /// <summary>LinkInfo header size offset.</summary>
    private const int InfoHeaderField = 4;

    /// <summary>LinkInfo flags offset.</summary>
    private const int InfoFlagsField = 8;

    /// <summary>ANSI target offset field.</summary>
    private const int AnsiTargetField = 16;

    /// <summary>Unicode target offset field.</summary>
    private const int UnicodeTargetField = 28;

    /// <summary>Drive prefix size.</summary>
    private const int RootLength = 2;

    /// <summary>Shortest absolute executable path length.</summary>
    private const int MinimumExecutableLength = 7;

    /// <summary>Rejects lossy Unicode identity decoding.</summary>
    private static readonly UnicodeEncoding IdentityEncoding = new(false, false, true);

    /// <summary>Characters that cannot identify an ordinary local executable.</summary>
    private static readonly SearchValues<char> InvalidIdentityCharacters = SearchValues.Create(new string(Path.GetInvalidPathChars()) + """:*?%/"<>|""");

    /// <summary>Reads an icon location or a local target.</summary>
    /// <param name="path">Validated shortcut path.</param>
    /// <param name="index">Resource index.</param>
    /// <returns>Unexpanded icon or target path.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static string Read(string path, out int index) => Read(path, out index, false);

    /// <summary>Reads a definite local executable identity without resolving or activating the link.</summary>
    /// <param name="path">Shortcut path.</param>
    /// <returns>Absolute executable path, or empty when identity is uncertain.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static string ExecutableTarget(string path) => Read(path, out _, true);

    /// <summary>Reads bounded metadata for icons or executable identity.</summary>
    /// <param name="path">Shortcut path.</param>
    /// <param name="index">Resource index.</param>
    /// <param name="executable">Whether a definite executable identity is required.</param>
    /// <returns>Metadata path or empty.</returns>
    private static string Read(string path, out int index, bool executable)
    {
        index = 0;
        try
        {
            using var stream = File.OpenRead(path);
            if (stream.Length is < HeaderSize or > MaximumBytes)
            {
                return string.Empty;
            }

            using var reader = new BinaryReader(stream, Encoding.Unicode);
            if (!ValidHeader(reader))
            {
                return string.Empty;
            }

            stream.Position = FlagsOffset;
            var flags = reader.ReadUInt32();
            if (executable && (flags & (LinkInfoFlag | UncertainTargetFlags)) != LinkInfoFlag)
            {
                return string.Empty;
            }

            stream.Position = IconIndexOffset;
            index = reader.ReadInt32();
            stream.Position = HeaderSize;
            SkipIdentity(reader, flags);

            var target = (flags & LinkInfoFlag) != 0 ? ReadTarget(reader, executable) : string.Empty;
            return ReadStrings(reader, flags, target, executable);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException)
        {
            return string.Empty;
        }
    }

    /// <summary>Checks the shell link fixed header identity.</summary>
    /// <param name="reader">Metadata reader.</param>
    /// <returns>Whether the link identity is recognized.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool ValidHeader(BinaryReader reader) => reader.ReadUInt32() == HeaderSize && new Guid(reader.ReadBytes(GuidBytes)) == new Guid("00021401-0000-0000-C000-000000000046");

    /// <summary>Skips the optional shell item list.</summary>
    /// <param name="reader">Metadata reader.</param>
    /// <param name="flags">Header flags.</param>
    private static void SkipIdentity(BinaryReader reader, uint flags)
    {
        if ((flags & 1) == 0)
        {
            return;
        }

        var idBytes = reader.ReadUInt16();
        reader.BaseStream.Position += idBytes;
    }

    /// <summary>Reads counted optional strings.</summary>
    /// <param name="reader">Metadata reader.</param>
    /// <param name="flags">Header flags.</param>
    /// <param name="target">Local base target.</param>
    /// <param name="executable">Whether icon strings must be ignored.</param>
    /// <returns>Explicit icon or target.</returns>
    private static string ReadStrings(BinaryReader reader, uint flags, string target, bool executable)
    {
        for (var flag = NameFlag; flag <= IconFlag; flag <<= 1)
        {
            if ((flags & flag) == 0)
            {
                continue;
            }

            var count = reader.ReadUInt16();
            var unicode = (flags & UnicodeFlag) != 0;
            var bytes = reader.ReadBytes(unicode ? count * sizeof(char) : count);
            if (bytes.Length != (unicode ? count * sizeof(char) : count))
            {
                return string.Empty;
            }

            if (flag == IconFlag)
            {
                return executable ? target : DecodeString(bytes, unicode);
            }
        }

        return target;
    }

    /// <summary>Decodes an optional metadata string.</summary>
    /// <param name="bytes">Encoded bytes.</param>
    /// <param name="unicode">Whether UTF-16 is used.</param>
    /// <returns>The decoded string.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static string DecodeString(ReadOnlySpan<byte> bytes, bool unicode) => unicode ? Encoding.Unicode.GetString(bytes) : Encoding.Latin1.GetString(bytes);

    /// <summary>Reads the local base path from LinkInfo.</summary>
    /// <param name="reader">Metadata reader.</param>
    /// <param name="executable">Whether strict executable validation is required.</param>
    /// <returns>Local target or empty.</returns>
    /// <exception cref="InvalidDataException">The LinkInfo block is invalid.</exception>
    private static string ReadTarget(BinaryReader reader, bool executable)
    {
        const int minimumHeader = 28;
        const int localOffsetField = 16;
        var start = reader.BaseStream.Position;
        var size = reader.ReadUInt32();
        if (size < minimumHeader || size > reader.BaseStream.Length - start)
        {
            throw new InvalidDataException("Invalid LinkInfo size.");
        }

        if (executable)
        {
            reader.BaseStream.Position = start;
            return ReadExecutableInfo(reader.ReadBytes((int)size));
        }

        reader.BaseStream.Position = start + localOffsetField;
        var offset = reader.ReadUInt32();
        var result = string.Empty;
        if (offset >= minimumHeader && offset < size)
        {
            reader.BaseStream.Position = start + offset;
            var bytes = new List<byte>();
            while (reader.BaseStream.Position < start + size)
            {
                var value = reader.ReadByte();
                if (value == 0)
                {
                    break;
                }

                bytes.Add(value);
            }

            result = Encoding.Latin1.GetString(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(bytes));
        }

        reader.BaseStream.Position = start + size;
        return result;
    }

    /// <summary>Validates a local LinkInfo target, preferring its Unicode representation.</summary>
    /// <param name="block">Bounded LinkInfo bytes.</param>
    /// <returns>A definite executable identity or empty.</returns>
    private static string ReadExecutableInfo(ReadOnlySpan<byte> block)
    {
        var header = BinaryPrimitives.ReadUInt32LittleEndian(block[InfoHeaderField..]);
        if (header is not (BasicInfoSize or UnicodeInfoSize))
        {
            return string.Empty;
        }

        if (header > block.Length || BinaryPrimitives.ReadUInt32LittleEndian(block[InfoFlagsField..]) != 1)
        {
            return string.Empty;
        }

        var unicode = header == UnicodeInfoSize;
        var offset = BinaryPrimitives.ReadUInt32LittleEndian(block[(unicode ? UnicodeTargetField : AnsiTargetField)..]);
        return offset < header || offset >= block.Length ? string.Empty : ValidateExecutable(ReadTerminated(block[(int)offset..], unicode));
    }

    /// <summary>Reads a terminated string confined to its LinkInfo block.</summary>
    /// <param name="bytes">Available bytes.</param>
    /// <param name="unicode">Whether UTF-16 is used.</param>
    /// <returns>The decoded string or empty.</returns>
    private static string ReadTerminated(ReadOnlySpan<byte> bytes, bool unicode)
    {
        var length = unicode ? bytes.Length / sizeof(char) : bytes.Length;
        var end = 0;
        while (end < length)
        {
            var value = unicode ? System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(bytes[(end * sizeof(char))..]) : bytes[end];
            if (value == 0)
            {
                break;
            }

            end++;
        }

        if (end == length)
        {
            return string.Empty;
        }

        return unicode ? IdentityEncoding.GetString(bytes[..(end * sizeof(char))]) : ReadAsciiTarget(bytes[..end]);
    }

    /// <summary>Rejects ambiguous code-page dependent ANSI executable identities.</summary>
    /// <param name="bytes">ANSI target bytes.</param>
    /// <returns>An ASCII path or empty.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static string ReadAsciiTarget(ReadOnlySpan<byte> bytes) => System.Text.Ascii.IsValid(bytes) ? Encoding.ASCII.GetString(bytes) : string.Empty;

    /// <summary>Accepts only a local drive absolute executable path.</summary>
    /// <param name="target">Decoded target.</param>
    /// <returns>The normalized identity or empty.</returns>
    private static string ValidateExecutable(string target)
    {
        if (target.Length < MinimumExecutableLength || !char.IsAsciiLetter(target[0]) || target[1] != ':' || target[RootLength] != '\\' || !target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            return string.Empty;
        }

        return target.AsSpan(RootLength).ContainsAny(InvalidIdentityCharacters) ? string.Empty : Path.GetFullPath(target);
    }
}
