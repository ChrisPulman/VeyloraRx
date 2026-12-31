// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace VeyloraRx.Ntfs;

/// <summary>Checks a local NTFS name under the current thread identity without following directory redirects.</summary>
public static partial class NtfsAccess
{
    /// <summary>Resolves a volume-relative name through individually listable directories.</summary>
    /// <param name="drive">Trusted local NTFS volume letter.</param>
    /// <param name="name">Rooted volume-relative name with exact on-disk spelling.</param>
    /// <returns>The volume serial and file reference, or null when access or identity cannot be established.</returns>
    public static (uint Serial, ulong Reference)? Resolve(char drive, ReadOnlySpan<char> name)
    {
        var start = name.LastIndexOf('\\') + 1;
        var parent = OpenDirectory(drive, name[..start], out _);
        if (parent == 0)
        {
            return null;
        }

        try
        {
            return Child(parent, name[start..], out _);
        }
        finally
        {
            _ = NativeMethods.CloseHandle(parent);
        }
    }

    /// <summary>Stages only visible aliases of an expected local file under the current identity.</summary>
    /// <param name="path">Trusted absolute drive path of the source file.</param>
    /// <param name="expected">Volume and file reference from the current index generation.</param>
    /// <param name="stage">Generation-local consumer for verified volume-relative names.</param>
    /// <param name="token">Indexing lifetime.</param>
    public static void VisitVerified(string path, (uint Serial, ulong Reference) expected, Action<ReadOnlySpan<char>> stage, CancellationToken token)
    {
        const int DrivePrefix = 2;
        if (path.Length <= DrivePrefix || path[1] != ':' || !Matches(path[0], path.AsSpan(DrivePrefix), expected))
        {
            return;
        }

        NtfsLinks.Visit(path, name => Matches(path[0], name, expected), stage, token);
    }

    /// <summary>Checks the native file attributes and extracts the complete NTFS reference.</summary>
    /// <param name="handle">An open file or directory.</param>
    /// <returns>Identity of a normal object or null for a redirect or failed query.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static (uint Serial, ulong Reference)? Inspect(nint handle) => Inspect(handle, out _);

    /// <summary>Reads the file identity and hard-link count in one system call.</summary>
    /// <param name="handle">Open entry.</param>
    /// <param name="links">Number of names sharing this file.</param>
    /// <returns>File identity or null for a failed or redirected query.</returns>
    internal static unsafe (uint Serial, ulong Reference)? Inspect(nint handle, out uint links)
    {
        const int Links = 10;
        const int Fields = 13;
        const int Serial = 7;
        const int High = 11;
        const int Low = 12;
        const int Shift = 32;
        uint* fields = stackalloc uint[Fields];
        if (NativeMethods.GetFileInformationByHandle(handle, fields) == 0)
        {
            links = 0;
            return null;
        }

        links = fields[Links];
        return Identity((FileAttributes)fields[0], fields[Serial], ((ulong)fields[High] << Shift) | fields[Low]);
    }

    /// <summary>Rejects all reparse points before opening another component.</summary>
    /// <param name="attributes">Attributes read through the handle.</param>
    /// <param name="serial">Volume serial.</param>
    /// <param name="reference">File reference including its sequence number.</param>
    /// <returns>Identity of a non-redirecting entry.</returns>
    internal static (uint Serial, ulong Reference)? Identity(FileAttributes attributes, uint serial, ulong reference) =>
        (attributes & FileAttributes.ReparsePoint) == 0 ? (serial, reference) : null;

    /// <summary>Restricts a relative open to one literal NTFS component.</summary>
    /// <param name="part">Untrusted component.</param>
    /// <returns>Whether the component is safe for a relative open.</returns>
    internal static bool Valid(ReadOnlySpan<char> part)
    {
        const int MaximumComponent = 255;
        return part.Length is > 0 and <= MaximumComponent && part is not ("." or "..") && !part.Contains('\\') && !part.ContainsAny(':', '/', '\0');
    }

    /// <summary>Opens a listable directory through checked ancestors.</summary>
    /// <param name="drive">Trusted local drive.</param>
    /// <param name="directory">Rooted directory with a trailing separator.</param>
    /// <param name="identity">Last verified directory when successful.</param>
    /// <returns>Owned directory handle or zero when unavailable.</returns>
    private static nint OpenDirectory(char drive, ReadOnlySpan<char> directory, out (uint Serial, ulong Reference) identity)
    {
        identity = default;
        if (!char.IsAsciiLetter(drive) || !directory.StartsWith("\\", StringComparison.Ordinal) || directory[^1] != '\\')
        {
            return 0;
        }

        ReadOnlySpan<char> root = ['\\', '?', '?', '\\', char.ToUpperInvariant(drive), ':', '\\'];
        var parent = DirectoryHandle(0, root, out identity);
        directory = directory[1..];
        while (parent != 0 && !directory.IsEmpty)
        {
            var separator = directory.IndexOf('\\');
            var part = directory[..separator];
            var child = Valid(part) ? DirectoryHandle(parent, part, out identity) : 0;
            _ = NativeMethods.CloseHandle(parent);
            parent = child;
            directory = directory[(separator + 1)..];
        }

        return parent;
    }

    /// <summary>Opens and inspects a single directory before descending.</summary>
    /// <param name="parent">Verified parent or zero for the drive root.</param>
    /// <param name="part">Native drive root or validated child name.</param>
    /// <param name="identity">Identity of the returned handle.</param>
    /// <returns>Owned directory handle or zero on failure.</returns>
    private static nint DirectoryHandle(nint parent, ReadOnlySpan<char> part, out (uint Serial, ulong Reference) identity)
    {
        identity = default;
        var handle = Open(parent, part, true);
        if (handle == 0)
        {
            return 0;
        }

        if (Inspect(handle) is { } current)
        {
            identity = current;
            return handle;
        }

        _ = NativeMethods.CloseHandle(handle);
        return 0;
    }

    /// <summary>Reads a literal file name relative to a verified directory.</summary>
    /// <param name="parent">Borrowed directory handle.</param>
    /// <param name="name">Single child component.</param>
    /// <param name="links">Number of names reported for the file.</param>
    /// <returns>Accessible file identity, if available.</returns>
    private static (uint Serial, ulong Reference)? Child(nint parent, ReadOnlySpan<char> name, out uint links)
    {
        links = 0;
        var file = Valid(name) ? Open(parent, name, false) : 0;
        if (file == 0)
        {
            return null;
        }

        try
        {
            return Inspect(file, out links);
        }
        finally
        {
            _ = NativeMethods.CloseHandle(file);
        }
    }

    /// <summary>Verifies both parts of the index identity after the access check.</summary>
    /// <param name="drive">Local drive.</param>
    /// <param name="name">Volume-relative alias.</param>
    /// <param name="expected">Expected volume and reference.</param>
    /// <returns>Whether this visible name still identifies the indexed object.</returns>
    private static bool Matches(char drive, ReadOnlySpan<char> name, (uint Serial, ulong Reference) expected) =>
        Resolve(drive, name) is { } current && current.Equals(expected);

    /// <summary>Opens one component relative to the checked directory, with no backup privilege bypass.</summary>
    /// <param name="parent">Directory handle, or zero for the trusted drive root.</param>
    /// <param name="name">Native root path or one component.</param>
    /// <param name="directory">Require directory listing access for ancestors.</param>
    /// <param name="byId">Treat the trailing binary name as an NTFS reference.</param>
    /// <returns>Owned handle or zero on failure.</returns>
    private static unsafe nint Open(nint parent, ReadOnlySpan<char> name, bool directory, bool byId = false)
    {
        const uint SynchronizeAndReadAttributes = 0x00100080;
        const uint ListDirectory = 1;
        const uint ShareAll = 7;
        const uint SynchronousOpenReparsePoint = 0x00200020;
        const uint OpenById = 0x2000;
        const uint DirectoryFile = 1;
        const uint NonDirectoryFile = 0x40;
        var access = directory ? SynchronizeAndReadAttributes | ListDirectory : SynchronizeAndReadAttributes;
        var options = SynchronousOpenReparsePoint | (byId ? OpenById : 0) | (directory ? DirectoryFile : NonDirectoryFile);
        fixed (char* text = name)
        {
            var size = (ushort)(name.Length * sizeof(char));
            var path = new UnicodeString(size, size, text);
            var attributes = new ObjectAttributes(sizeof(ObjectAttributes), parent, &path, 0, 0, 0);
            nint handle;
            nint* status = stackalloc nint[2];
            return NativeMethods.NtOpenFile(&handle, access, &attributes, status, ShareAll, options) == 0 ? handle : 0;
        }
    }

    /// <summary>Native counted UTF-16 string.</summary>
    /// <param name="length">Byte length.</param>
    /// <param name="capacity">Byte capacity.</param>
    /// <param name="text">Pinned text.</param>
    [StructLayout(LayoutKind.Sequential)]
    internal readonly unsafe ref struct UnicodeString(ushort length, ushort capacity, char* text)
    {
        /// <summary>Gets the length in bytes.</summary>
        internal ushort Length { get; } = length;

        /// <summary>Gets the allocation size in bytes.</summary>
        internal ushort Capacity { get; } = capacity;

        /// <summary>Gets the borrowed string.</summary>
        internal char* Text { get; } = text;
    }

    /// <summary>Native object manager path relative to a directory handle.</summary>
    /// <param name="size">Structure size.</param>
    /// <param name="parent">Directory handle.</param>
    /// <param name="name">Counted path.</param>
    /// <param name="flags">Object flags.</param>
    /// <param name="security">Security descriptor.</param>
    /// <param name="quality">Security quality of service.</param>
    [StructLayout(LayoutKind.Sequential)]
    internal readonly unsafe ref struct ObjectAttributes(int size, nint parent, UnicodeString* name, uint flags, nint security, nint quality)
    {
        /// <summary>Gets the structure size.</summary>
        internal int Size { get; } = size;

        /// <summary>Gets the opened parent directory.</summary>
        internal nint Parent { get; } = parent;

        /// <summary>Gets the borrowed name.</summary>
        internal UnicodeString* Name { get; } = name;

        /// <summary>Gets the object flags.</summary>
        internal uint Flags { get; } = flags;

        /// <summary>Gets the security descriptor.</summary>
        internal nint Security { get; } = security;

        /// <summary>Gets the security quality of service.</summary>
        internal nint Quality { get; } = quality;
    }

    /// <summary>Handle-relative native operations.</summary>
    private static partial class NativeMethods
    {
        /// <summary>Opens an existing file.</summary>
        /// <param name="handle">Output handle.</param>
        /// <param name="access">Required rights.</param>
        /// <param name="attributes">Object name.</param>
        /// <param name="status">Completion status.</param>
        /// <param name="share">Sharing mode.</param>
        /// <param name="options">Open flags.</param>
        /// <returns>Native status.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("ntdll.dll")]
        internal static unsafe partial int NtOpenFile(nint* handle, uint access, ObjectAttributes* attributes, nint* status, uint share, uint options);

        /// <summary>Reads the volume, reference and attributes through one handle.</summary>
        /// <param name="handle">File handle.</param>
        /// <param name="information">File information buffer.</param>
        /// <returns>Nonzero on success.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("kernel32.dll")]
        internal static unsafe partial int GetFileInformationByHandle(nint handle, uint* information);

        /// <summary>Releases a file or directory.</summary>
        /// <param name="handle">Owned handle.</param>
        /// <returns>Nonzero on success.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("kernel32.dll")]
        internal static partial int CloseHandle(nint handle);
    }
}
