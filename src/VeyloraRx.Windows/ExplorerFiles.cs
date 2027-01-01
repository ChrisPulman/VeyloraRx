// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.ComponentModel;
using System.IO.Enumeration;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace VeyloraRx.Windows;

/// <summary>Performs bounded-memory Windows file operations without replacing existing items.</summary>
public static partial class ExplorerFiles
{
    /// <summary>Defines the prefix length of numbered DOS devices.</summary>
    private const int DevicePrefixLength = 3;

    /// <summary>Defines the two DWORDs before native pointer fields.</summary>
    private const int CopyParameterPrefix = 8;

    /// <summary>Defines the DWORD copy-flags offset.</summary>
    private const int CopyFlagsOffset = 4;

    /// <summary>Defines the maximum native copy structure size.</summary>
    private const int CopyParameterCapacity = 32;

    /// <summary>Defines the context pointer slot after the structure header.</summary>
    private const int CopyContextSlot = 2;

    /// <summary>Extracts the Windows error code from a native copy HRESULT.</summary>
    private const int NativeErrorMask = 0xFFFF;

    /// <summary>Bounds the active directory handles, buffers and recursion stack.</summary>
    private const int MaximumDepth = 128;

    /// <summary>Reuses the invalid character table across all entries in a copy.</summary>
    private static readonly char[] InvalidCharacters = Path.GetInvalidFileNameChars();

    /// <summary>Visits hidden and system entries and fails visibly on an unreadable directory.</summary>
    private static readonly EnumerationOptions TreeOptions = new() { AttributesToSkip = 0, IgnoreInaccessible = false };

    /// <summary>Copies a file or an ordinary folder tree without merging or replacing destinations.</summary>
    /// <param name="source">The source file.</param>
    /// <param name="destinationDirectory">The existing destination directory.</param>
    /// <param name="token">Cancellation for the native transfer.</param>
    /// <exception cref="IOException">The destination is inside the source tree.</exception>
    /// <exception cref="Win32Exception">The destination exists or Windows rejected the copy or publication.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Copy(string source, string destinationDirectory, CancellationToken token) =>
        CopyTracked(source, destinationDirectory, new(token));

    /// <summary>Moves a file or directory within its volume without replacing any item.</summary>
    /// <param name="source">The source item.</param>
    /// <param name="destinationDirectory">The existing destination directory.</param>
    /// <param name="token">Cancellation checked before starting the atomic rename.</param>
    public static void Move(string source, string destinationDirectory, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var sourcePath = Path.GetFullPath(source);

        // Omitting MOVEFILE_COPY_ALLOWED also rejects cross-volume files and mounted volumes.
        Complete(MoveFileExW(sourcePath, Destination(sourcePath, destinationDirectory), 0), token);
    }

    /// <summary>Renames an item in its current directory without replacing any item.</summary>
    /// <param name="source">The source file or directory.</param>
    /// <param name="name">A single valid Windows item name.</param>
    /// <exception cref="ArgumentException">The source is a volume root.</exception>
    public static void Rename(string source, string name)
    {
        ValidateName(name);
        var sourcePath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(source));
        var parent = Path.GetDirectoryName(sourcePath) ?? throw new ArgumentException("A volume root cannot be renamed.", nameof(source));
        Complete(MoveFileExW(sourcePath, Path.Combine(parent, name), 0), CancellationToken.None);
    }

    /// <summary>Creates an empty text document without replacing an existing item.</summary>
    /// <param name="directory">Destination folder.</param>
    /// <param name="name">Single file name with an optional text extension.</param>
    public static void NewTextFile(string directory, string name)
    {
        const string Extension = ".txt";
        ValidateName(name);
        var leaf = name.EndsWith(Extension, StringComparison.OrdinalIgnoreCase) ? name : name + Extension;
        using var handle = File.OpenHandle(Path.Combine(Path.GetFullPath(directory), leaf), FileMode.CreateNew, FileAccess.Write);
    }

    /// <summary>Creates a new folder, failing if its name is already occupied.</summary>
    /// <param name="directory">The existing parent directory.</param>
    /// <param name="name">A single valid Windows folder name.</param>
    public static void NewFolder(string directory, string name)
    {
        ValidateName(name);
        Complete(CreateDirectoryW(Path.Combine(Path.GetFullPath(directory), name), 0), CancellationToken.None);
    }

    /// <summary>Shares the same counters throughout a folder tree.</summary>
    /// <param name="source">File or folder to copy.</param>
    /// <param name="destinationDirectory">Existing destination folder.</param>
    /// <param name="meter">Shared progress and cancellation.</param>
    /// <exception cref="IOException">The destination is inside the source tree.</exception>
    /// <exception cref="Win32Exception">The destination exists or Windows rejected the copy or publication.</exception>
    internal static void CopyTracked(string source, string destinationDirectory, TransferMeter meter)
    {
        var token = meter.Token;
        token.ThrowIfCancellationRequested();
        var sourcePath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(source));
        var destination = Destination(sourcePath, destinationDirectory);
        var attributes = File.GetAttributes(sourcePath);
        var directory = (attributes & FileAttributes.Directory) != 0;
        var parent = Path.GetDirectoryName(destination)!;
        if (directory)
        {
            CheckEntry(attributes, sourcePath);
            sourcePath = ResolveDirectory(sourcePath);
            parent = ResolveDirectory(parent);
            if (parent.Equals(sourcePath, StringComparison.OrdinalIgnoreCase) || parent.StartsWith(sourcePath + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                throw new IOException("Choose a destination outside the source folder.");
            }

            destination = Path.Join(parent, Path.GetFileName(destination));
        }

        if (Path.Exists(destination))
        {
            const int AlreadyExists = 183;
            throw new Win32Exception(AlreadyExists);
        }

        var staging = Path.Join(parent, meter.StagingName ?? NewStagingName());
        var state = GCHandle.Alloc(meter);
        try
        {
            if (directory)
            {
                CopyBranch(sourcePath, staging, MaximumDepth, state, token);
            }
            else
            {
                CopyLeaf(sourcePath, staging, state, token);
            }

            PublishCopy(staging, destination, token);
        }
        finally
        {
            state.Free();
        }
    }

    /// <summary>Creates a fixed-length sibling name independent of source component length.</summary>
    /// <returns>A new name reserved when the worker creates its file or directory.</returns>
    internal static string NewStagingName() => $".VeyloraRx-{Guid.NewGuid():N}.partial";

    /// <summary>Publishes one completed root without replacing a destination created during the transfer.</summary>
    /// <param name="staging">Exclusive sibling containing the completed file or tree.</param>
    /// <param name="destination">Final name in the same directory.</param>
    /// <param name="token">Cancellation checked before entering the rename.</param>
    internal static void PublishCopy(string staging, string destination, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Complete(MoveFileExW(staging, destination, 0), token);
    }

    /// <summary>Rejects link traversal and implicit downloads inside a recursive copy.</summary>
    /// <param name="attributes">Current filesystem attributes.</param>
    /// <param name="path">Item to report.</param>
    /// <exception cref="NotSupportedException">The tree contains a redirected or unavailable item.</exception>
    internal static void CheckEntry(FileAttributes attributes, string path)
    {
        const FileAttributes Recall = (FileAttributes)0x00440000;
        if ((attributes & (FileAttributes.ReparsePoint | FileAttributes.Offline | Recall)) != 0)
        {
            throw new NotSupportedException($"Use Windows Explorer to copy linked or provider-managed items. Stopped at {path}");
        }
    }

    /// <summary>Converts an immediately preceding Windows result to an exception.</summary>
    /// <param name="result">The native BOOL result.</param>
    /// <param name="token">The operation cancellation.</param>
    /// <exception cref="Win32Exception">Windows rejects the operation.</exception>
    internal static void Complete(int result, CancellationToken token)
    {
        if (result != 0)
        {
            return;
        }

        var error = Marshal.GetLastPInvokeError();
        token.ThrowIfCancellationRequested();
        throw new Win32Exception(error);
    }

    /// <summary>Converts a native copy HRESULT to cancellation or a Windows exception.</summary>
    /// <param name="result">The native HRESULT.</param>
    /// <param name="token">The operation cancellation.</param>
    /// <exception cref="Win32Exception">Windows rejects the copy.</exception>
    internal static void CompleteCopy(int result, CancellationToken token)
    {
        if (result >= 0)
        {
            return;
        }

        token.ThrowIfCancellationRequested();
        throw new Win32Exception(result & NativeErrorMask);
    }

    /// <summary>Checks cancellation and counts completed native file chunks.</summary>
    /// <param name="message">The native progress message.</param>
    /// <param name="data">The rooted transfer meter.</param>
    /// <returns>COPYFILE2_PROGRESS_CANCEL or COPYFILE2_PROGRESS_CONTINUE.</returns>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    internal static unsafe uint Progress(nint message, nint data)
    {
        const int ChunkFinished = 2;
        const int HeaderBytes = 16;
        const int Handles = 2;
        var meter = (TransferMeter)GCHandle.FromIntPtr(data).Target!;
        if (meter.Token.IsCancellationRequested)
        {
            return 1;
        }

        if (message != 0 && *(int*)message == ChunkFinished)
        {
            // COPYFILE2_MESSAGE header, stream and flags, two handles, then the chunk number.
            var offset = HeaderBytes + (Handles * IntPtr.Size) + sizeof(long);
            meter.Advance(*(long*)(message + offset));
        }

        return 0;
    }

    /// <summary>Resolves ancestor junctions and short names before testing containment.</summary>
    /// <param name="path">An existing directory.</param>
    /// <returns>The normalized native path.</returns>
    /// <exception cref="Win32Exception">The directory cannot be opened or resolved.</exception>
    private static unsafe string ResolveDirectory(string path)
    {
        const uint BackupSemantics = 0x02000000;
        const int Capacity = 32_768;
        using var directory = CreateFileW(path, 0, FileShare.ReadWrite | FileShare.Delete, 0, FileMode.Open, BackupSemantics, 0);
        char* buffer = stackalloc char[Capacity];
        var length = GetFinalPathNameByHandleW(directory, buffer, Capacity, 0);
        if (length == 0)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }

        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(length, (uint)Capacity);
        return new(buffer, 0, (int)length);
    }

    /// <summary>Streams a depth-first copy, retaining only the active directory chain.</summary>
    /// <param name="source">Source directory.</param>
    /// <param name="destination">New directory to create exclusively.</param>
    /// <param name="remaining">Remaining safe depth.</param>
    /// <param name="state">Shared native progress context.</param>
    /// <param name="token">Transfer lifetime.</param>
    /// <exception cref="NotSupportedException">The depth limit was reached.</exception>
    private static void CopyBranch(string source, string destination, int remaining, GCHandle state, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (remaining == 0)
        {
            throw new NotSupportedException("Use Windows Explorer to copy folders deeper than 128 levels.");
        }

        Complete(CreateDirectoryW(destination, 0), token);
        var entries = new FileSystemEnumerable<(string Path, FileAttributes Attributes)>(
            source,
            static (ref FileSystemEntry entry) => (entry.ToFullPath(), entry.Attributes),
            TreeOptions);
        foreach (var (path, attributes) in entries)
        {
            token.ThrowIfCancellationRequested();
            CheckEntry(attributes, path);
            var leaf = Path.GetFileName(path);
            ValidateName(leaf);
            var target = Path.Join(destination, leaf);
            if ((attributes & FileAttributes.Directory) != 0)
            {
                CopyBranch(path, target, remaining - 1, state, token);
            }
            else
            {
                CopyLeaf(path, target, state, token);
            }
        }
    }

    /// <summary>Transfers one file using the operation's shared cancellation context.</summary>
    /// <param name="sourcePath">Source file.</param>
    /// <param name="destination">New file path.</param>
    /// <param name="state">Rooted transfer meter.</param>
    /// <param name="token">Transfer lifetime.</param>
    private static unsafe void CopyLeaf(string sourcePath, string destination, GCHandle state, CancellationToken token)
    {
        // COPYFILE2_PROGRESS_CANCEL removes only the incomplete destination Windows created.
        Span<byte> buffer = stackalloc byte[CopyParameterCapacity];
        var parameters = buffer[..(CopyParameterPrefix + (DevicePrefixLength * IntPtr.Size))];
        parameters.Clear();
        BinaryPrimitives.WriteUInt32LittleEndian(parameters, (uint)parameters.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(parameters[CopyFlagsOffset..], 1);
        fixed (byte* native = parameters)
        {
            *(nint*)(native + CopyParameterPrefix + IntPtr.Size) = (nint)(delegate* unmanaged[Stdcall]<nint, nint, uint>)&Progress;
            *(nint*)(native + CopyParameterPrefix + (CopyContextSlot * IntPtr.Size)) = GCHandle.ToIntPtr(state);
            CompleteCopy(CopyFile2(sourcePath, destination, native), token);
        }
    }

    /// <summary>Builds a destination from the source leaf, rejecting volume roots.</summary>
    /// <param name="source">The normalized source.</param>
    /// <param name="directory">The destination parent.</param>
    /// <returns>The normalized destination.</returns>
    private static string Destination(string source, string directory)
    {
        var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(source));
        ValidateName(name);
        return Path.Combine(Path.GetFullPath(directory), name);
    }

    /// <summary>Rejects separators, aliases, invalid characters and reserved Windows devices.</summary>
    /// <param name="name">The proposed single item name.</param>
    /// <exception cref="ArgumentException">The name is not a safe Windows item name.</exception>
    private static void ValidateName(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var stem = name.AsSpan(0, name.IndexOf('.') is var dot && dot >= 0 ? dot : name.Length).TrimEnd();
        if (name.IndexOfAny(InvalidCharacters) >= 0 || name[^1] is '.' or ' ' || IsDevice(stem))
        {
            throw new ArgumentException("Use a valid Windows file or folder name.", nameof(name));
        }
    }

    /// <summary>Recognizes DOS device aliases, including aliases with extensions.</summary>
    /// <param name="stem">The name before its first extension.</param>
    /// <returns>Whether Windows reserves the name.</returns>
    private static bool IsDevice(ReadOnlySpan<char> stem) =>
        stem.Equals("CON", StringComparison.OrdinalIgnoreCase)
        || stem.Equals("PRN", StringComparison.OrdinalIgnoreCase)
        || stem.Equals("AUX", StringComparison.OrdinalIgnoreCase)
        || stem.Equals("NUL", StringComparison.OrdinalIgnoreCase)
        || stem.Equals("CONIN$", StringComparison.OrdinalIgnoreCase)
        || stem.Equals("CONOUT$", StringComparison.OrdinalIgnoreCase)
        || IsNumberedDevice(stem);

    /// <summary>Checks numbered serial and parallel port aliases.</summary>
    /// <param name="stem">The name before its extension.</param>
    /// <returns>Whether the name is a port alias.</returns>
    private static bool IsNumberedDevice(ReadOnlySpan<char> stem) =>
        stem.Length == DevicePrefixLength + 1
        && (stem[..DevicePrefixLength].Equals("COM", StringComparison.OrdinalIgnoreCase) || stem[..DevicePrefixLength].Equals("LPT", StringComparison.OrdinalIgnoreCase))
        && stem[DevicePrefixLength] is >= '1' and <= '9' or '¹' or '²' or '³';

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial SafeFileHandle CreateFileW(string path, uint access, FileShare share, nint security, FileMode mode, uint flags, nint template);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static unsafe partial uint GetFinalPathNameByHandleW(SafeFileHandle handle, char* path, uint capacity, uint flags);

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static unsafe partial int CopyFile2(string source, string destination, byte* parameters);

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int MoveFileExW(string source, string destination, uint flags);

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int CreateDirectoryW(string path, nint security);
}
