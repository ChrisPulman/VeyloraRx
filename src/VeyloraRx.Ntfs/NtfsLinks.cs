// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace VeyloraRx.Ntfs;

/// <summary>Expands hard links inside the indexer before staging an authorized generation.</summary>
public static partial class NtfsLinks
{
    /// <summary>Maximum UTF-16 path storage including its terminator.</summary>
    private const int Capacity = 32_768;

    /// <summary>Visits each permitted volume-relative name, including the input name.</summary>
    /// <param name="path">Trusted local file path on the volume being indexed.</param>
    /// <param name="authorize">Check scope, ancestor visibility and file identity for each candidate under the client identity.</param>
    /// <param name="stage">Consumes a borrowed name. Discard the entire generation on failure.</param>
    /// <param name="token">Indexing lifetime.</param>
    /// <exception cref="Win32Exception">The link set could not be read in full.</exception>
    public static unsafe void Visit(string path, Func<ReadOnlySpan<char>, bool> authorize, Action<ReadOnlySpan<char>> stage, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var buffer = ArrayPool<char>.Shared.Rent(Capacity);
        try
        {
            var length = Capacity;
            nint search;
            fixed (char* name = buffer.AsSpan(0, Capacity))
            {
                search = NativeMethods.FindFirstFileName(path, 0, ref length, name);
            }

            if (search == -1)
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            }

            try
            {
                Drain(search, buffer.AsSpan(0, Capacity), Next, authorize, stage, token);
            }
            finally
            {
                _ = NativeMethods.FindClose(search);
            }
        }
        finally
        {
            ArrayPool<char>.Shared.Return(buffer, true);
        }
    }

    /// <summary>Processes the first name and requires an explicit end-of-file result.</summary>
    /// <param name="search">Open enumeration.</param>
    /// <param name="buffer">Storage containing the first name.</param>
    /// <param name="next">Gets the next name or a Windows error.</param>
    /// <param name="authorize">Independent access check for each name.</param>
    /// <param name="stage">Authorized name consumer.</param>
    /// <param name="token">Indexing lifetime.</param>
    /// <exception cref="Win32Exception">Enumeration failed before completion.</exception>
    /// <exception cref="InvalidDataException">A name was empty or unterminated.</exception>
    internal static void Drain(nint search, Span<char> buffer, Func<nint, Span<char>, int> next, Func<ReadOnlySpan<char>, bool> authorize, Action<ReadOnlySpan<char>> stage, CancellationToken token)
    {
        const int EndOfFile = 38;
        int error;
        do
        {
            token.ThrowIfCancellationRequested();
            var length = buffer.IndexOf('\0');
            if (length <= 0)
            {
                throw new InvalidDataException("Invalid NTFS link name.");
            }

            var name = buffer[..length];
            if (authorize(name))
            {
                stage(name);
            }

            token.ThrowIfCancellationRequested();
            error = next(search, buffer);
        }
        while (error == 0);

        if (error != EndOfFile)
        {
            throw new Win32Exception(error);
        }
    }

    /// <summary>Reads another link without allocating a managed string.</summary>
    /// <param name="search">Open enumeration.</param>
    /// <param name="buffer">Name storage.</param>
    /// <returns>Zero on success or the immediate Windows error.</returns>
    private static unsafe int Next(nint search, Span<char> buffer)
    {
        var length = buffer.Length;
        fixed (char* name = buffer)
        {
            return NativeMethods.FindNextFileName(search, ref length, name) != 0 ? 0 : Marshal.GetLastPInvokeError();
        }
    }

    /// <summary>Source-generated file name enumeration imports.</summary>
    private static partial class NativeMethods
    {
        /// <summary>Starts a hard link enumeration.</summary>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("kernel32.dll", EntryPoint = "FindFirstFileNameW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
        internal static unsafe partial nint FindFirstFileName(string path, uint flags, ref int length, char* name);

        /// <summary>Continues a hard link enumeration.</summary>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("kernel32.dll", EntryPoint = "FindNextFileNameW", SetLastError = true)]
        internal static unsafe partial int FindNextFileName(nint search, ref int length, char* name);

        /// <summary>Closes an enumeration handle.</summary>
        /// <param name="search">Owned enumeration.</param>
        /// <returns>Nonzero when closed.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("kernel32.dll")]
        internal static partial int FindClose(nint search);
    }
}
