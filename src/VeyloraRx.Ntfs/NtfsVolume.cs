// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace VeyloraRx.Ntfs;

/// <summary>Owns a read-only volume handle for explicitly allowed NTFS journal operations.</summary>
[System.Diagnostics.DebuggerDisplay("Closed = {_handle.IsClosed}")]
public sealed partial class NtfsVolume : IDisposable
{
    /// <summary>Native end-of-enumeration result.</summary>
    private const int EndOfFile = 38;

    /// <summary>Owned operating-system handle.</summary>
    private readonly SafeFileHandle _handle;

    /// <summary>Native boundary used by each read.</summary>
    private readonly Reader _read;

    /// <summary>Initializes a new instance of the <see cref="NtfsVolume"/> class.</summary>
    /// <param name="drive">Local drive letter.</param>
    /// <param name="privileged">Whether the separately installed indexer owns volume-read permission.</param>
    public NtfsVolume(char drive, bool privileged)
        : this(Open(drive, privileged, NativeOpen), NativeRead)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="NtfsVolume"/> class.</summary>
    /// <param name="handle">Owned volume handle.</param>
    /// <param name="read">Controlled native boundary.</param>
    internal NtfsVolume(SafeFileHandle handle, Reader read)
    {
        _handle = handle;
        _read = read;
    }

    /// <summary>Represents one synchronous native request without boxing its spans.</summary>
    /// <param name="handle">Volume handle.</param>
    /// <param name="control">Allowed operation.</param>
    /// <param name="input">Request structure.</param>
    /// <param name="output">Caller-owned result storage.</param>
    /// <param name="written">Result byte count.</param>
    /// <param name="error">Native error on failure.</param>
    /// <returns>Whether the native request succeeded.</returns>
    internal delegate bool Reader(SafeFileHandle handle, uint control, ReadOnlySpan<byte> input, Span<byte> output, out int written, out int error);

    /// <summary>Releases the volume handle.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _handle.Dispose();

    /// <summary>Reads journal information, records or MFT enumeration into caller-owned storage.</summary>
    /// <param name="control">Query, enumerate, read, or unprivileged journal-read control.</param>
    /// <param name="input">Native request structure.</param>
    /// <param name="output">Result storage.</param>
    /// <returns>Bytes written, or zero at the end of enumeration.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The control requests an unsupported operation.</exception>
    /// <exception cref="ObjectDisposedException">The handle has been closed.</exception>
    /// <exception cref="Win32Exception">Windows refused or failed the read.</exception>
    public int Read(uint control, ReadOnlySpan<byte> input, Span<byte> output)
    {
        ObjectDisposedException.ThrowIf(_handle.IsClosed, this);
        if (control is not (0x900F4 or 0x900B3 or 0x900BB or 0x903AB))
        {
            throw new ArgumentOutOfRangeException(nameof(control));
        }

        if (_read(_handle, control, input, output, out var written, out var error))
        {
            return written;
        }

        return error == EndOfFile ? 0 : throw new Win32Exception(error);
    }

    /// <summary>Validates a drive letter and opens the corresponding read-only device.</summary>
    /// <param name="drive">Local drive letter.</param>
    /// <param name="privileged">Whether volume read access is requested.</param>
    /// <param name="open">Native handle factory.</param>
    /// <returns>Owned handle.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The drive is not an ASCII letter.</exception>
    /// <exception cref="Win32Exception">The handle could not be opened.</exception>
    internal static SafeFileHandle Open(char drive, bool privileged, Func<string, uint, (SafeFileHandle Handle, int Error)> open)
    {
        const uint ReadAccess = 0x80000000;
        drive = char.ToUpperInvariant(drive);
        if (drive is < 'A' or > 'Z')
        {
            throw new ArgumentOutOfRangeException(nameof(drive));
        }

        var path = privileged ? $@"\\.\{drive}:" : $@"{drive}:\";
        var result = open(path, privileged ? ReadAccess : 0);
        if (!result.Handle.IsInvalid)
        {
            return result.Handle;
        }

        result.Handle.Dispose();
        throw new Win32Exception(result.Error);
    }

    /// <summary>Opens a root directory or volume without requesting write access.</summary>
    /// <param name="path">Validated device path.</param>
    /// <param name="access">Read permission or zero for a root metadata handle.</param>
    /// <returns>The handle and its immediate native result.</returns>
    internal static (SafeFileHandle Handle, int Error) NativeOpen(string path, uint access)
    {
        const uint Share = 7;
        const uint OpenExisting = 3;
        const uint BackupSemantics = 0x02000000;
        var handle = NativeMethods.CreateFile(path, access, Share, 0, OpenExisting, BackupSemantics, 0);
        return (handle, Marshal.GetLastPInvokeError());
    }

    /// <summary>Invokes one synchronous, read-only device request.</summary>
    /// <param name="handle">Volume handle.</param>
    /// <param name="control">Allowed operation.</param>
    /// <param name="input">Request structure.</param>
    /// <param name="output">Result storage.</param>
    /// <param name="written">Returned byte count.</param>
    /// <param name="error">Immediate native error.</param>
    /// <returns>Whether the request succeeded.</returns>
    private static unsafe bool NativeRead(SafeFileHandle handle, uint control, ReadOnlySpan<byte> input, Span<byte> output, out int written, out int error)
    {
        fixed (byte* request = input)
        {
            fixed (byte* result = output)
            {
                var success = NativeMethods.DeviceIoControl(handle, control, request, input.Length, result, output.Length, out written, 0) != 0;
                error = Marshal.GetLastPInvokeError();
                return success;
            }
        }
    }

    /// <summary>Owns source-generated Windows imports.</summary>
    private static partial class NativeMethods
    {
        /// <summary>Opens a filesystem device.</summary>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
        internal static partial SafeFileHandle CreateFile(string path, uint access, uint share, nint security, uint creation, uint flags, nint template);

        /// <summary>Reads filesystem control data.</summary>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("kernel32.dll", SetLastError = true)]
        internal static unsafe partial int DeviceIoControl(SafeFileHandle handle, uint control, void* input, int inputLength, void* output, int outputLength, out int written, nint overlapped);
    }
}
