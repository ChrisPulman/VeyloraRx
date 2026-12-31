// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Ntfs;

/// <summary>Verifies sibling names in one bounded synchronous operation.</summary>
public static partial class NtfsAccess
{
    /// <summary>One bit in a 64-bit mask per sibling.</summary>
    internal const int MaskBits = 64;

    /// <summary>Gets the maximum number of candidates represented in one result mask.</summary>
    public static int BatchSize => MaskBits;

    /// <summary>Identifies a listable directory under the current thread identity.</summary>
    /// <param name="drive">Trusted local drive.</param>
    /// <param name="directory">Volume-relative directory including its trailing separator.</param>
    /// <returns>Directory identity or null if access or resolution failed.</returns>
    public static (uint Serial, ulong Reference)? ResolveDirectory(char drive, ReadOnlySpan<char> directory)
    {
        var handle = OpenDirectory(drive, directory, out var parent);
        if (handle == 0)
        {
            return null;
        }

        _ = NativeMethods.CloseHandle(handle);
        return parent;
    }

    /// <summary>Checks sibling files under one identity. Revalidates the parent path before returning any results.</summary>
    /// <param name="drive">Trusted local drive.</param>
    /// <param name="directory">Volume-relative directory including its trailing separator.</param>
    /// <param name="expected">Volume serial and parent directory reference from the index generation.</param>
    /// <param name="entries">Borrowed literal child names and expected NTFS references, at most 64.</param>
    /// <param name="token">Indexing lifetime.</param>
    /// <returns>Bit i is set for a verified file at index i. Reconcile journal changes before publication.</returns>
    /// <exception cref="ArgumentOutOfRangeException">More than one mask of results was requested.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static ulong VerifyBatch(char drive, ReadOnlySpan<char> directory, (uint Serial, ulong Reference) expected, ReadOnlySpan<(string Name, ulong Reference)> entries, CancellationToken token) =>
        VerifyBatch(drive, directory, expected, entries, stackalloc uint[MaskBits], token);

    /// <summary>Reports link counts for verified entries using the same file handles.</summary>
    /// <param name="drive">Trusted drive.</param>
    /// <param name="directory">Indexed directory.</param>
    /// <param name="expected">Expected directory identity.</param>
    /// <param name="entries">Child records.</param>
    /// <param name="links">One link count per entry.</param>
    /// <param name="token">Indexing lifetime.</param>
    /// <returns>Mask of verified names.</returns>
    internal static ulong VerifyBatch(
        char drive,
        ReadOnlySpan<char> directory,
        (uint Serial, ulong Reference) expected,
        ReadOnlySpan<(string Name, ulong Reference)> entries,
        Span<uint> links,
        CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(entries.Length, BatchSize);
        token.ThrowIfCancellationRequested();
        var handle = OpenDirectory(drive, directory, out var parent);
        if (handle == 0)
        {
            return 0;
        }

        ulong mask = 0;
        try
        {
            if (!parent.Equals(expected))
            {
                return 0;
            }

            for (var index = 0; index < entries.Length; index++)
            {
                token.ThrowIfCancellationRequested();
                ref readonly var entry = ref entries[index];
                if (Child(handle, entry.Name, out links[index]) is { } file && file.Equals((expected.Serial, entry.Reference)))
                {
                    mask |= 1UL << index;
                }
            }
        }
        finally
        {
            _ = NativeMethods.CloseHandle(handle);
        }

        token.ThrowIfCancellationRequested();
        return Revalidate(drive, directory, expected, mask);
    }

    /// <summary>Discards the batch if the path stopped granting access or changed identity.</summary>
    /// <param name="drive">Trusted local drive.</param>
    /// <param name="directory">Original directory path.</param>
    /// <param name="expected">Original identity.</param>
    /// <param name="mask">Provisional matches.</param>
    /// <returns>Verified matches.</returns>
    internal static ulong Revalidate(char drive, ReadOnlySpan<char> directory, (uint Serial, ulong Reference) expected, ulong mask) =>
        ResolveDirectory(drive, directory) is { } actual && actual.Equals(expected) ? mask : 0;
}
