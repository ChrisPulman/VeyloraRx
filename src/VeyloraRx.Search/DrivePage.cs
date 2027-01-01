// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Runtime.InteropServices;

namespace VeyloraRx.Search;

/// <summary>A bounded packed page of filenames with shared directory prefixes.</summary>
/// <remarks>The backing buffer belongs to the page and must not be modified after creation or loading.</remarks>
[System.Diagnostics.DebuggerDisplay("Count = {Count}, Bytes = {_data.Length}")]
public sealed class DrivePage
{
    /// <summary>Maximum packed buffer size.</summary>
    internal const int MaximumBytes = 16 * 1024 * 1024;

    /// <summary>Format identifier.</summary>
    private const int Magic = 0x31505244;

    /// <summary>Supported packed format version.</summary>
    private const int Version = 1;

    /// <summary>Three packed header integers.</summary>
    private const int HeaderSize = 12;

    /// <summary>Four packed entry integers.</summary>
    private const int EntrySize = 16;

    /// <summary>Number of integer fields per record.</summary>
    private const int EntryFields = 4;

    /// <summary>Number of integer fields in the header.</summary>
    private const int HeaderFields = 3;

    /// <summary>Filename offset field within an entry.</summary>
    private const int NameOffsetField = 2;

    /// <summary>Filename length field within an entry.</summary>
    private const int NameLengthField = 3;

    /// <summary>Maximum entries per page.</summary>
    private const int MaximumCount = 4_096;

    /// <summary>Maximum Windows path characters.</summary>
    private const int MaximumPathLength = 32_767;

    /// <summary>Filter pages large enough to amortize the two filter tables.</summary>
    private const int FilterThreshold = 256;

    /// <summary>Five low bits of each letter produce a case-insensitive ASCII signature.</summary>
    private const int LetterBits = 5;

    /// <summary>Letter mask.</summary>
    private const int LetterMask = (1 << LetterBits) - 1;

    /// <summary>Signature length.</summary>
    private const int Fragment = 3;

    /// <summary>The first two characters select a word. The third selects a bit.</summary>
    private const int WordCount = 1 << (LetterBits * 2);

    /// <summary>Remove the ASCII case bit and keep digits distinct from letters.</summary>
    private const int CaseMask = 0x5F;

    /// <summary>Groups containing non-ASCII names follow the single-character masks.</summary>
    private const int UnicodeGroups = WordCount + CaseMask + 1;

    /// <summary>Start of the variable-length table of hashed triple masks.</summary>
    private const int BucketStart = UnicodeGroups + 1;

    /// <summary>One bit per ordered group in each mask.</summary>
    private const int Groups = sizeof(uint) * 8;

    /// <summary>Characters forbidden in a filename.</summary>
    private static readonly char[] InvalidNameCharacters = Path.GetInvalidFileNameChars();

    /// <summary>Owned packed storage.</summary>
    private readonly byte[] _data;

    /// <summary>Optional negative filter. A hit always requires full comparison.</summary>
    private readonly uint[]? _filter;

    /// <summary>Entries per candidate group, rounded up to include a partial last group.</summary>
    private readonly int _groupSize;

    /// <summary>Validated entry count.</summary>
    private readonly int _count;

    /// <summary>Initializes a new instance of the <see cref="DrivePage"/> class.</summary>
    /// <param name="data">Owned buffer.</param>
    /// <param name="count">Entry count.</param>
    private DrivePage(byte[] data, int count)
    {
        _data = data;
        _count = count;
        _groupSize = (count + Groups - 1) / Groups;
        if (count >= FilterThreshold)
        {
            _filter = BuildFilter();
        }
    }

    /// <summary>Gets the versioned backing buffer without copying it.</summary>
    public byte[] Data => _data;

    /// <summary>Gets the number of filenames in the page.</summary>
    public int Count => _count;

    /// <summary>Packs at most 4096 fully qualified file paths in their supplied order.</summary>
    /// <param name="paths">Paths in folder enumeration order.</param>
    /// <returns>A page retaining only its packed buffer.</returns>
    /// <exception cref="ArgumentException">A path is not fully qualified or is too long.</exception>
    public static DrivePage Create(IReadOnlyList<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(paths.Count, MaximumCount);
        var normalized = new string[paths.Count];
        var directories = new Dictionary<string, int>(StringComparer.Ordinal).GetAlternateLookup<ReadOnlySpan<char>>();
        var size = HeaderSize + (EntrySize * paths.Count);
        for (var i = 0; i < paths.Count; i++)
        {
            var path = paths[i];
            if (!Path.IsPathFullyQualified(path) || path.Length > MaximumPathLength)
            {
                throw new ArgumentException("A fully qualified bounded file path is required.", nameof(paths));
            }

            path = Path.GetFullPath(path);
            var name = Path.GetFileName(path.AsSpan());
            ValidateName(name);
            var directory = path.AsSpan(0, path.Length - name.Length);
            normalized[i] = path;
            if (directories.TryAdd(directory, 0))
            {
                size += directory.Length * sizeof(char);
            }

            size += name.Length * sizeof(char);
        }

        ArgumentOutOfRangeException.ThrowIfGreaterThan(size, MaximumBytes);
        var data = new byte[size];
        var integers = MemoryMarshal.Cast<byte, int>(data.AsSpan(0, HeaderSize + (EntrySize * paths.Count)));
        integers[0] = Magic;
        integers[1] = Version;
        integers[2] = paths.Count;
        var offset = HeaderSize + (EntrySize * paths.Count);
        for (var i = 0; i < normalized.Length; i++)
        {
            var path = normalized[i];
            var name = Path.GetFileName(path.AsSpan());
            var directory = path.AsSpan(0, path.Length - name.Length);
            var directoryOffset = directories[directory];
            if (directoryOffset == 0)
            {
                directoryOffset = offset;
                directories[directory] = offset;
                directory.CopyTo(MemoryMarshal.Cast<byte, char>(data.AsSpan(offset, directory.Length * sizeof(char))));
                offset += directory.Length * sizeof(char);
            }

            var record = HeaderFields + (i * EntryFields);
            integers[record] = directoryOffset;
            integers[record + 1] = directory.Length;
            integers[record + NameOffsetField] = offset;
            integers[record + NameLengthField] = name.Length;
            name.CopyTo(MemoryMarshal.Cast<byte, char>(data.AsSpan(offset, name.Length * sizeof(char))));
            offset += name.Length * sizeof(char);
        }

        return new(data, paths.Count);
    }

    /// <summary>Validates a bounded cache buffer and its containment within a root before retaining it.</summary>
    /// <param name="data">Packed data whose ownership transfers to this page.</param>
    /// <param name="root">The fully qualified volume or directory root.</param>
    /// <returns>A page using the supplied buffer without copying.</returns>
    /// <exception cref="InvalidDataException">The page format or a stored path is invalid.</exception>
    /// <exception cref="ArgumentException">The root is not fully qualified.</exception>
    public static DrivePage Load(byte[] data, string root)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(root);
        if (!Path.IsPathFullyQualified(root))
        {
            throw new ArgumentException("A fully qualified root is required.", nameof(root));
        }

        var rootPath = Path.GetFullPath(root);
        rootPath = Path.EndsInDirectorySeparator(rootPath) ? rootPath : rootPath + Path.DirectorySeparatorChar;

        var count = ValidateHeader(data);
        var contentStart = HeaderSize + (EntrySize * count);
        if (contentStart > data.Length)
        {
            throw new InvalidDataException("The packed page records are truncated.");
        }

        var records = MemoryMarshal.Cast<byte, int>(data.AsSpan(HeaderSize, EntrySize * count));
        var directories = new HashSet<long>();
        for (var i = 0; i < count; i++)
        {
            var record = records.Slice(i * EntryFields, EntryFields);
            var directory = ((long)record[0] << 32) | (uint)record[1];
            ValidateEntry(data, record, contentStart, rootPath, directories.Add(directory));
        }

        return new(data, count);
    }

    /// <summary>Reuses this validated page and its filter when every freshly enumerated path matches in order.</summary>
    /// <param name="paths">Current fully qualified paths in enumeration order.</param>
    /// <returns>This page on an exact match, otherwise a newly packed page.</returns>
    public DrivePage Refresh(IReadOnlyList<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        if (paths.Count != _count)
        {
            return Create(paths);
        }

        var records = MemoryMarshal.Cast<byte, int>(_data.AsSpan(HeaderSize, EntrySize * _count));
        for (var i = 0; i < _count; i++)
        {
            var record = records.Slice(i * EntryFields, EntryFields);
            var path = paths[i].AsSpan();
            var directoryLength = record[1];
            if (path.Length != directoryLength + record[NameLengthField]
                || !path[..directoryLength].SequenceEqual(MemoryMarshal.Cast<byte, char>(_data.AsSpan(record[0], directoryLength * sizeof(char))))
                || !path[directoryLength..].SequenceEqual(MemoryMarshal.Cast<byte, char>(_data.AsSpan(record[NameOffsetField], record[NameLengthField] * sizeof(char)))))
            {
                return Create(paths);
            }
        }

        return this;
    }

    /// <summary>Appends filename substring matches using ordinal case-insensitive comparison.</summary>
    /// <param name="query">Literal filename text, including spaces and punctuation.</param>
    /// <param name="matches">Destination containing any earlier results.</param>
    /// <param name="limit">Maximum total result count, including earlier results.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Search(string query, List<string> matches, int limit) => Search(query, matches, limit, null, null);

    /// <summary>Counts only eligible paths towards the result limit, including within a single packed page.</summary>
    /// <param name="query">Literal filename text.</param>
    /// <param name="matches">Reusable output buffer.</param>
    /// <param name="limit">Maximum total results.</param>
    /// <param name="seen">Optional ordinal path set shared with earlier results. Accepted paths are added to it.</param>
    /// <param name="updates">Optional file and subtree changes since indexing.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Search(string query, List<string> matches, int limit, HashSet<string>? seen, DriveUpdates? updates) =>
        Search(query, matches, limit, seen, updates, CancellationToken.None);

    /// <summary>Counts only eligible paths while observing superseded searches between packed entries.</summary>
    /// <param name="query">Literal filename text.</param>
    /// <param name="matches">Reusable output buffer.</param>
    /// <param name="limit">Maximum total results.</param>
    /// <param name="seen">Optional ordinal path set shared with earlier results.</param>
    /// <param name="updates">Optional file and subtree changes since indexing.</param>
    /// <param name="token">Search lifetime, checked even for candidates that do not match.</param>
    public void Search(string query, List<string> matches, int limit, HashSet<string>? seen, DriveUpdates? updates, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(matches);
        token.ThrowIfCancellationRequested();
        if (updates?.LostEvents == true || matches.Count >= limit)
        {
            return;
        }

        var candidates = Candidates(query);
        if (candidates == 0)
        {
            return;
        }

        var comparison = Comparison(query);
        var records = MemoryMarshal.Cast<byte, int>(_data.AsSpan(HeaderSize, EntrySize * _count));
        while (candidates != 0)
        {
            var (start, end) = TakeGroup(ref candidates);
            for (var i = start; i < end; i++)
            {
                token.ThrowIfCancellationRequested();
                var record = records.Slice(i * EntryFields, EntryFields);
                var name = MemoryMarshal.Cast<byte, char>(_data.AsSpan(record[NameOffsetField], record[NameLengthField] * sizeof(char)));
                if (!name.Contains(query.AsSpan(), comparison))
                {
                    continue;
                }

                var directory = MemoryMarshal.Cast<byte, char>(_data.AsSpan(record[0], record[1] * sizeof(char)));
                Collect(directory, name, matches, seen, updates);
                if (matches.Count == limit)
                {
                    return;
                }
            }
        }
    }

    /// <summary>Visits matching packed paths without allocating a result list or limiting candidates.</summary>
    /// <param name="query">Mandatory filename fragment, possibly empty.</param>
    /// <param name="visit">Receives the directory and filename. Return false to stop.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Visit(string query, Func<ReadOnlySpan<char>, ReadOnlySpan<char>, bool> visit) => Visit(query, visit, CancellationToken.None);

    /// <summary>Visits matching paths while checking cancellation even for names rejected by the exact comparison.</summary>
    /// <param name="query">Mandatory filename fragment, possibly empty.</param>
    /// <param name="visit">Receives the directory and filename. Return false to stop.</param>
    /// <param name="token">Search lifetime, checked before filtering and between packed candidates.</param>
    public void Visit(string query, Func<ReadOnlySpan<char>, ReadOnlySpan<char>, bool> visit, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(visit);
        token.ThrowIfCancellationRequested();
        var candidates = Candidates(query);
        if (candidates == 0)
        {
            return;
        }

        var comparison = Comparison(query);
        var records = MemoryMarshal.Cast<byte, int>(_data.AsSpan(HeaderSize, EntrySize * _count));
        while (candidates != 0)
        {
            var (start, end) = TakeGroup(ref candidates);
            for (var i = start; i < end; i++)
            {
                token.ThrowIfCancellationRequested();
                var record = records.Slice(i * EntryFields, EntryFields);
                var name = MemoryMarshal.Cast<byte, char>(_data.AsSpan(record[NameOffsetField], record[NameLengthField] * sizeof(char)));
                if (name.Contains(query.AsSpan(), comparison)
                    && !visit(MemoryMarshal.Cast<byte, char>(_data.AsSpan(record[0], record[1] * sizeof(char))), name))
                {
                    return;
                }
            }
        }
    }

    /// <summary>Rejects stale and duplicate paths before allocating a result string.</summary>
    /// <param name="directory">Packed directory including its final separator.</param>
    /// <param name="name">Packed filename.</param>
    /// <param name="matches">Accepted paths.</param>
    /// <param name="seen">Ordinal paths already returned.</param>
    /// <param name="updates">Live changes to exclude.</param>
    private static void Collect(ReadOnlySpan<char> directory, ReadOnlySpan<char> name, List<string> matches, HashSet<string>? seen, DriveUpdates? updates)
    {
        const int StackLimit = 512;
        if (seen is null && updates is null)
        {
            matches.Add(string.Concat(directory, name));
            return;
        }

        var length = directory.Length + name.Length;
        char[]? rented = null;
        Span<char> path = length <= StackLimit ? stackalloc char[length] : (rented = System.Buffers.ArrayPool<char>.Shared.Rent(length)).AsSpan(0, length);
        try
        {
            directory.CopyTo(path);
            name.CopyTo(path[directory.Length..]);
            if (updates?.Contains(path) == true || seen?.GetAlternateLookup<ReadOnlySpan<char>>().Contains(path) == true)
            {
                return;
            }

            var target = new string(path);
            _ = seen?.Add(target);
            matches.Add(target);
        }
        finally
        {
            if (rented is not null)
            {
                System.Buffers.ArrayPool<char>.Shared.Return(rented);
            }
        }
    }

    /// <summary>Checks the packed header and returns its bounded count.</summary>
    /// <param name="data">Packed buffer.</param>
    /// <returns>The validated entry count.</returns>
    /// <exception cref="InvalidDataException">The header or buffer length is invalid.</exception>
    private static int ValidateHeader(byte[] data)
    {
        if (data.Length < HeaderSize || data.Length > MaximumBytes || (data.Length & 1) != 0)
        {
            throw new InvalidDataException("The packed page length is invalid.");
        }

        var header = MemoryMarshal.Cast<byte, int>(data.AsSpan(0, HeaderSize));
        var count = header[2];
        if (header[0] != Magic || header[1] != Version || (uint)count > MaximumCount)
        {
            throw new InvalidDataException("The packed page header is invalid.");
        }

        return count;
    }

    /// <summary>Validates the offsets and contained path in one entry.</summary>
    /// <param name="data">Packed buffer.</param>
    /// <param name="record">Entry fields.</param>
    /// <param name="contentStart">First string byte.</param>
    /// <param name="rootPath">Canonical root prefix.</param>
    /// <param name="checkDirectory">Whether this entry references different directory bytes.</param>
    /// <exception cref="InvalidDataException">An entry is malformed or escapes the root.</exception>
    private static void ValidateEntry(byte[] data, ReadOnlySpan<int> record, int contentStart, string rootPath, bool checkDirectory)
    {
        ValidateRange(record[0], record[1], contentStart, data.Length);
        ValidateRange(record[2], record[3], contentStart, data.Length);
        if ((long)record[1] + record[3] > MaximumPathLength)
        {
            throw new InvalidDataException("The packed path is too long.");
        }

        if (checkDirectory)
        {
            var directory = new string(MemoryMarshal.Cast<byte, char>(data.AsSpan(record[0], record[1] * sizeof(char))));
            if (!directory.StartsWith(rootPath, StringComparison.OrdinalIgnoreCase)
                || directory[^1] != Path.DirectorySeparatorChar
                || directory.Contains('\0')
                || !Path.GetFullPath(directory).Equals(directory, StringComparison.Ordinal))
            {
                throw new InvalidDataException("The packed directory is outside the root or is not canonical.");
            }
        }

        ValidateName(MemoryMarshal.Cast<byte, char>(data.AsSpan(record[2], record[3] * sizeof(char))));
    }

    /// <summary>Checks a packed string slice without overflowing.</summary>
    /// <param name="offset">Byte offset.</param>
    /// <param name="length">Character count.</param>
    /// <param name="minimum">First permissible byte offset.</param>
    /// <param name="dataLength">Buffer size.</param>
    /// <exception cref="InvalidDataException">The string range is invalid.</exception>
    private static void ValidateRange(int offset, int length, int minimum, int dataLength)
    {
        if (offset < minimum || (offset & 1) != 0 || length <= 0 || length > MaximumPathLength || (long)offset + ((long)length * sizeof(char)) > dataLength)
        {
            throw new InvalidDataException("The packed string range is invalid.");
        }
    }

    /// <summary>Checks that text is a literal filename.</summary>
    /// <param name="name">Filename characters.</param>
    /// <exception cref="InvalidDataException">The name is empty, a dot segment, or contains forbidden characters.</exception>
    private static void ValidateName(ReadOnlySpan<char> name)
    {
        if (name.IsEmpty || name.SequenceEqual(".") || name.SequenceEqual("..") || name.IndexOfAny(InvalidNameCharacters) >= 0)
        {
            throw new InvalidDataException("The packed filename is invalid.");
        }
    }

    /// <summary>Digits have no case variants. Other text keeps Windows ordinal case matching.</summary>
    /// <param name="query">Literal search text.</param>
    /// <returns>The exact comparison for every candidate in this page.</returns>
    private static StringComparison Comparison(string query)
    {
        foreach (var value in query)
        {
            if (!char.IsAsciiDigit(value))
            {
                return StringComparison.OrdinalIgnoreCase;
            }
        }

        return StringComparison.Ordinal;
    }

    /// <summary>Maps a folded triple to a group mask. Collisions only add candidates.</summary>
    /// <param name="length">Combined size of the page table and the power-of-two group table.</param>
    /// <param name="triple">Fifteen low bits from three characters.</param>
    /// <returns>Index in the second table.</returns>
    private static int Bucket(int length, int triple)
    {
        const uint Multiplier = 2_654_435_761;
        const int Shift = (sizeof(uint) * 8) - (LetterBits * 2);
        var hash = (int)(unchecked((uint)triple * Multiplier) >> Shift);
        return BucketStart + (hash & (length - BucketStart - 1));
    }

    /// <summary>Tests both ends of a pair and checks every possible preceding character, including the zero prefix.</summary>
    /// <param name="query">One or two ASCII characters.</param>
    /// <param name="filter">Page index.</param>
    /// <returns>Groups that can contain the query.</returns>
    private static uint ShortCandidates(string query, uint[] filter)
    {
        var groups = filter[WordCount + (query[0] & CaseMask)];
        if (query.Length == 1)
        {
            return groups;
        }

        groups &= filter[WordCount + (query[1] & CaseMask)];
        var bit = 1U << (query[1] & LetterMask);
        for (var word = query[0] & LetterMask; word < WordCount; word += LetterMask + 1)
        {
            if ((filter[word] & bit) != 0)
            {
                return groups;
            }
        }

        return 0;
    }

    /// <summary>Consumes the lowest remaining bit so both APIs preserve packed order.</summary>
    /// <param name="candidates">Remaining groups.</param>
    /// <returns>Half-open range of records.</returns>
    private (int Start, int End) TakeGroup(ref uint candidates)
    {
        if (candidates == uint.MaxValue)
        {
            candidates = 0;
            return (0, _count);
        }

        var start = System.Numerics.BitOperations.TrailingZeroCount(candidates) * _groupSize;
        candidates &= candidates - 1;
        return (start, Math.Min(_count, start + _groupSize));
    }

    /// <summary>Prepares an in-memory filter from validated names, independent of the cache format.</summary>
    /// <returns>Group masks and character triples found on this page.</returns>
    private uint[] BuildFilter()
    {
        // Limit group masks to two bytes per name by rounding the bucket count down.
        var buckets = 1 << System.Numerics.BitOperations.Log2((uint)Math.Min(WordCount, _count >> 1));
        var filter = new uint[BucketStart + buckets];
        var records = MemoryMarshal.Cast<byte, int>(_data.AsSpan(HeaderSize, EntrySize * _count));
        for (var i = 0; i < _count; i++)
        {
            var record = records.Slice(i * EntryFields, EntryFields);
            var name = MemoryMarshal.Cast<byte, char>(_data.AsSpan(record[NameOffsetField], record[NameLengthField] * sizeof(char)));
            var group = 1U << (i / _groupSize);
            var word = 0;
            foreach (var letter in name)
            {
                var folded = letter;
                if (!char.IsAscii(letter))
                {
                    filter[UnicodeGroups] |= group;
                    folded = char.ToUpperInvariant(letter);
                }

                filter[WordCount + (folded & CaseMask)] |= group;
                var code = folded & LetterMask;
                filter[word] |= 1U << code;
                var triple = (word << LetterBits) | code;
                filter[Bucket(filter.Length, triple)] |= group;
                word = triple & (WordCount - 1);
            }
        }

        return filter;
    }

    /// <summary>Rejects only definite misses. Remaining names receive exact ordinal comparisons.</summary>
    /// <param name="query">Literal search text.</param>
    /// <returns>Candidate group mask or all bits for a linear scan.</returns>
    private uint Candidates(string query)
    {
        if (_filter is null || query.Length == 0)
        {
            return uint.MaxValue;
        }

        if (!System.Text.Ascii.IsValid(query))
        {
            return _filter[UnicodeGroups];
        }

        if (query.Length < Fragment)
        {
            return ShortCandidates(query, _filter);
        }

        var groups = uint.MaxValue;
        var word = ((query[0] & LetterMask) << LetterBits) | (query[1] & LetterMask);
        foreach (var letter in query.AsSpan(Fragment - 1))
        {
            var code = letter & LetterMask;
            if ((_filter[word] & (1U << code)) == 0)
            {
                return 0;
            }

            var triple = (word << LetterBits) | code;
            groups &= _filter[Bucket(_filter.Length, triple)];
            if (groups == 0)
            {
                return 0;
            }

            word = triple & (WordCount - 1);
        }

        return groups;
    }
}
