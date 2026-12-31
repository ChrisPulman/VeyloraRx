// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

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

    /// <summary>Copies one file with native cancellation and fail-if-exists semantics.</summary>
    /// <param name="source">The source file.</param>
    /// <param name="destinationDirectory">The existing destination directory.</param>
    /// <param name="token">Cancellation for the native transfer.</param>
    /// <exception cref="NotSupportedException">The source is a directory.</exception>
    public static unsafe void Copy(string source, string destinationDirectory, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var sourcePath = Path.GetFullPath(source);
        var destination = Destination(sourcePath, destinationDirectory);
        if ((File.GetAttributes(sourcePath) & FileAttributes.Directory) != 0)
        {
            throw new NotSupportedException("Copying directories is not supported.");
        }

        var state = GCHandle.Alloc(token);
        try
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
        finally
        {
            state.Free();
        }
    }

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

    /// <summary>Creates a new folder, failing if its name is already occupied.</summary>
    /// <param name="directory">The existing parent directory.</param>
    /// <param name="name">A single valid Windows folder name.</param>
    public static void NewFolder(string directory, string name)
    {
        ValidateName(name);
        Complete(CreateDirectoryW(Path.Combine(Path.GetFullPath(directory), name), 0), CancellationToken.None);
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

    /// <summary>Checks cancellation while the owning copy keeps the token rooted.</summary>
    /// <param name="message">The native progress message.</param>
    /// <param name="data">The rooted cancellation token.</param>
    /// <returns>COPYFILE2_PROGRESS_CANCEL or COPYFILE2_PROGRESS_CONTINUE.</returns>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    internal static uint Progress(nint message, nint data) =>
        ((CancellationToken)GCHandle.FromIntPtr(data).Target!).IsCancellationRequested ? 1U : 0U;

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
        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name[^1] is '.' or ' ' || IsDevice(stem))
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
