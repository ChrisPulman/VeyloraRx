// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Enumeration;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security;

namespace VeyloraRx.Search;

/// <summary>Discovers connected volumes and streams file names without opening file contents.</summary>
public static partial class DriveScan
{
    /// <summary>Marks cloud placeholders that require recall when opened.</summary>
    private const FileAttributes RecallOnOpen = (FileAttributes)0x40000;

    /// <summary>Marks cloud placeholders that require recall when read.</summary>
    private const FileAttributes RecallOnDataAccess = (FileAttributes)0x400000;

    /// <summary>Attributes excluded without querying file contents or resolving links.</summary>
    private const FileAttributes SkippedAttributes = FileAttributes.Hidden | FileAttributes.System
        | FileAttributes.Offline | RecallOnOpen | RecallOnDataAccess;

    /// <summary>The bounded buffer used by each active directory enumerator.</summary>
    private const int DirectoryBufferSize = 16_384;

    /// <summary>Gets ready fixed, removable, and mapped network volume roots.</summary>
    /// <returns>The fully qualified roots currently available to the user.</returns>
    /// <remarks>Call on a worker: readiness probes can wait for the operating system.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static string[] Roots() => Roots(GetVolumes);

    /// <summary>Streams fully qualified file paths with memory proportional to directory depth.</summary>
    /// <param name="root">The directory to scan.</param>
    /// <param name="token">The token checked between directory entries.</param>
    /// <returns>A lazy metadata-only traversal. Inaccessible entries and directory links are skipped.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IEnumerable<string> Files(string root, CancellationToken token) =>
        Files(root, static () => { }, token);

    /// <summary>Traverses one root and reports gaps that prevent journal reuse.</summary>
    /// <param name="root">Directory to traverse.</param>
    /// <param name="gap">Receives a notification if part of the traversal fails.</param>
    /// <param name="token">Scan lifetime.</param>
    /// <returns>Accessible file paths.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IEnumerable<string> Files(string root, Action gap, CancellationToken token) =>
        StreamFiles(root, gap, null, token);

    /// <summary>Streams a live change while pruning superseded directories.</summary>
    /// <param name="root">Directory to traverse.</param>
    /// <param name="obsolete">Checks a directory against newer events.</param>
    /// <param name="token">Watcher lifetime.</param>
    /// <returns>Remaining file paths.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static IEnumerable<string> LiveFiles(string root, Func<string, bool> obsolete, CancellationToken token) =>
        StreamFiles(root, static () => { }, obsolete, token);

    /// <summary>Isolates failures while probing the supplied volumes.</summary>
    /// <param name="getVolumes">The operating-system volume provider.</param>
    /// <returns>Available volume roots.</returns>
    internal static string[] Roots(Func<IEnumerable<DriveScanVolume>> getVolumes)
    {
        var roots = new List<string>();
        try
        {
            foreach (var volume in getVolumes())
            {
                try
                {
                    if (volume.Type() is DriveType.Fixed or DriveType.Removable or DriveType.Network && volume.Ready())
                    {
                        roots.Add(volume.Root());
                    }
                }
                catch (Exception error) when (Unavailable(error))
                {
                    // A disconnected network drive must not hide other connected drives.
                }
            }
        }
        catch (Exception error) when (Unavailable(error))
        {
            // Keep roots already discovered if the operating system's volume list changes.
        }

        return [.. roots];
    }

    /// <summary>Traverses directory metadata through independently testable operating-system boundaries.</summary>
    /// <param name="root">The explicit traversal root.</param>
    /// <param name="openDirectory">Opens a single metadata enumerator.</param>
    /// <param name="getAttributes">Reads root metadata.</param>
    /// <param name="token">The cooperative cancellation token.</param>
    /// <param name="obsolete">Optional live directory check.</param>
    /// <returns>Fully qualified file names.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static IEnumerable<string> Files(
        string root,
        Func<string, IEnumerator<DriveScanEntry>> openDirectory,
        Func<string, FileAttributes> getAttributes,
        CancellationToken token,
        Func<string, bool>? obsolete = null) => Files(root, openDirectory, getAttributes, static () => { }, token, obsolete);

    /// <summary>Accepts ordinary entries without native work and checks only reparse metadata for cloud entries.</summary>
    /// <param name="path">Full entry path.</param>
    /// <param name="attributes">Previously obtained metadata.</param>
    /// <returns>Whether the entry is local and safe to enumerate.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool Eligible(string path, FileAttributes attributes) =>
        Eligible(path, attributes, CloudState);

    /// <summary>Checks local metadata through a synthetic cloud-state boundary.</summary>
    /// <param name="path">Full entry path.</param>
    /// <param name="attributes">Previously obtained metadata.</param>
    /// <param name="cloudState">Returns native placeholder state, or an invalid state for unavailable or unknown tags.</param>
    /// <returns>Whether the entry is local and safe to enumerate.</returns>
    internal static bool Eligible(string path, FileAttributes attributes, Func<string, uint> cloudState)
    {
        if ((attributes & SkippedAttributes) != 0)
        {
            return false;
        }

        if ((attributes & FileAttributes.ReparsePoint) == 0)
        {
            return true;
        }

        var state = cloudState(path);
        return (state & 0x31) == 1;
    }

    /// <summary>Reads only directory-entry metadata; never opens file data or requests hydration.</summary>
    /// <param name="path">Full reparse entry path.</param>
    /// <returns>The cloud placeholder state, or an invalid state.</returns>
    internal static uint CloudState(string path)
    {
        var handle = NativeMethods.FindFirstFile(Path.TrimEndingDirectorySeparator(path), out var data);
        if (handle == -1)
        {
            return uint.MaxValue;
        }

        _ = NativeMethods.FindClose(handle);
        return PlaceholderState(data.Attributes, data.Tag);
    }

    /// <summary>Allows only the Windows Cloud tag family and fully available placeholder states.</summary>
    /// <param name="attributes">Native attributes.</param>
    /// <param name="tag">Native reparse tag.</param>
    /// <returns>The cloud state or an invalid state for arbitrary reparse points.</returns>
    internal static uint PlaceholderState(uint attributes, uint tag) =>
        (tag & 0xFFFF0FFF) == 0x9000001A ? NativeMethods.CfGetPlaceholderStateFromAttributeTag(attributes, tag) : uint.MaxValue;

    /// <summary>Shares the native directory and attribute delegates between full and live scans.</summary>
    /// <param name="root">Directory to traverse.</param>
    /// <param name="gap">Incomplete traversal notification.</param>
    /// <param name="obsolete">Optional watcher check.</param>
    /// <param name="token">Scan lifetime.</param>
    /// <returns>Files observed by this traversal.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static IEnumerable<string> StreamFiles(string root, Action gap, Func<string, bool>? obsolete, CancellationToken token) =>
        Files(root, OpenDirectory, File.GetAttributes, gap, token, obsolete);

    /// <summary>Traverses using the supplied metadata providers with gap reporting.</summary>
    /// <param name="root">Directory to traverse.</param>
    /// <param name="openDirectory">Directory enumerator factory.</param>
    /// <param name="getAttributes">Metadata reader.</param>
    /// <param name="gap">Receives notifications of inaccessible paths.</param>
    /// <param name="token">Scan lifetime.</param>
    /// <param name="obsolete">Optional live directory check.</param>
    /// <returns>Accessible file paths.</returns>
    private static IEnumerable<string> Files(
        string root,
        Func<string, IEnumerator<DriveScanEntry>> openDirectory,
        Func<string, FileAttributes> getAttributes,
        Action gap,
        CancellationToken token,
        Func<string, bool>? obsolete = null)
    {
        token.ThrowIfCancellationRequested();
        var fullRoot = Path.GetFullPath(root);
        if (obsolete?.Invoke(fullRoot) == true)
        {
            yield break;
        }

        if (!CanScan(fullRoot, getAttributes))
        {
            gap();
            yield break;
        }

        var directories = new Stack<(string Path, IEnumerator<DriveScanEntry> Items)>();
        PushDirectory(fullRoot, directories, openDirectory, gap, obsolete);
        try
        {
            while (directories.TryPeek(out var directory))
            {
                token.ThrowIfCancellationRequested();
                if (obsolete?.Invoke(directory.Path) == true || !MoveNext(directory.Items, gap))
                {
                    directories.Pop().Items.Dispose();
                    continue;
                }

                token.ThrowIfCancellationRequested();
                var entry = directory.Items.Current;
                if (entry.IsDirectory)
                {
                    PushDirectory(entry.Path, directories, openDirectory, gap, obsolete);
                }
                else
                {
                    yield return entry.Path;
                }
            }
        }
        finally
        {
            foreach (var directory in directories)
            {
                directory.Items.Dispose();
            }
        }
    }

    /// <summary>Defers individual drive probes until each can be isolated.</summary>
    /// <returns>The current operating-system drive handles.</returns>
    private static IEnumerable<DriveScanVolume> GetVolumes()
    {
        foreach (var drive in DriveInfo.GetDrives())
        {
            yield return new(() => drive.Name, () => drive.DriveType, () => drive.IsReady);
        }
    }

    /// <summary>Rejects inaccessible root directories, unavailable cloud roots, and arbitrary link roots.</summary>
    /// <param name="root">The fully qualified root.</param>
    /// <param name="getAttributes">The metadata provider.</param>
    /// <returns>Whether the root can be scanned.</returns>
    private static bool CanScan(string root, Func<string, FileAttributes> getAttributes)
    {
        try
        {
            var attributes = getAttributes(root);

            // Explicit roots may carry Hidden/System (including Windows volume roots).
            const FileAttributes RootSkipped = SkippedAttributes & ~(FileAttributes.Hidden | FileAttributes.System);
            return (attributes & (RootSkipped | FileAttributes.Directory)) == FileAttributes.Directory
                && Eligible(root, attributes & ~(FileAttributes.Hidden | FileAttributes.System));
        }
        catch (Exception error) when (Unavailable(error))
        {
            return false;
        }
    }

    /// <summary>Opens a bounded native metadata enumeration without recursion or content access.</summary>
    /// <param name="path">The directory to open.</param>
    /// <returns>The directory entry enumerator.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static IEnumerator<DriveScanEntry> OpenDirectory(string path) =>
        new FileSystemEnumerable<DriveScanEntry>(
            path,
            static (ref FileSystemEntry entry) => new(entry.ToFullPath(), entry.IsDirectory),
            new EnumerationOptions { IgnoreInaccessible = false, AttributesToSkip = SkippedAttributes, BufferSize = DirectoryBufferSize })
        {
            ShouldIncludePredicate = static (ref FileSystemEntry entry) => (entry.Attributes & FileAttributes.ReparsePoint) == 0 || Eligible(entry.ToFullPath(), entry.Attributes),
        }.GetEnumerator();

    /// <summary>Adds one directory handle while isolating a directory that disappeared or lost access.</summary>
    /// <param name="path">The directory to open.</param>
    /// <param name="directories">The active depth-first traversal stack.</param>
    /// <param name="openDirectory">The directory metadata provider.</param>
    /// <param name="gap">Reports an interrupted traversal.</param>
    /// <param name="obsolete">Checks whether the candidate changed during native enumeration.</param>
    private static void PushDirectory(
        string path,
        Stack<(string Path, IEnumerator<DriveScanEntry> Items)> directories,
        Func<string, IEnumerator<DriveScanEntry>> openDirectory,
        Action gap,
        Func<string, bool>? obsolete)
    {
        if (obsolete?.Invoke(path) == true)
        {
            return;
        }

        try
        {
            directories.Push((path, openDirectory(path)));
        }
        catch (Exception error) when (Unavailable(error))
        {
            gap();
        }
    }

    /// <summary>Advances an enumerator while isolating operating-system failures.</summary>
    /// <param name="directory">The active directory handle.</param>
    /// <param name="gap">Reports an interrupted traversal.</param>
    /// <returns>Whether another entry is available.</returns>
    private static bool MoveNext(IEnumerator<DriveScanEntry> directory, Action gap)
    {
        try
        {
            return directory.MoveNext();
        }
        catch (Exception error) when (Unavailable(error))
        {
            gap();
            return false;
        }
    }

    /// <summary>Identifies expected removable-volume and access failures.</summary>
    /// <param name="error">The failure to classify.</param>
    /// <returns>Whether traversal should skip the unavailable entry.</returns>
    private static bool Unavailable(Exception error) => error is IOException or UnauthorizedAccessException or SecurityException;

    /// <summary>Contains only the required fields of the native WIN32_FIND_DATAW metadata buffer.</summary>
    [StructLayout(LayoutKind.Explicit, Size = 592)]
    private readonly struct FindData
    {
        /// <summary>Native file attributes.</summary>
        [FieldOffset(0)]
        private readonly uint _attributes;

        /// <summary>Reparse tag stored in dwReserved0.</summary>
        [FieldOffset(36)]
        private readonly uint _tag;

        /// <summary>Gets native attributes.</summary>
        internal uint Attributes => _attributes;

        /// <summary>Gets native reparse tag.</summary>
        internal uint Tag => _tag;
    }

    /// <summary>Owns Windows metadata imports.</summary>
    private static partial class NativeMethods
    {
        /// <summary>Invokes a Windows metadata API.</summary>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("kernel32.dll", EntryPoint = "FindFirstFileW", StringMarshalling = StringMarshalling.Utf16)]
        internal static partial nint FindFirstFile(string path, out FindData data);

        /// <summary>Invokes a Windows metadata API.</summary>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static partial bool FindClose(nint handle);

        /// <summary>Invokes a Windows metadata API.</summary>
        /// <param name="attributes">Native attributes.</param>
        /// <param name="tag">Native reparse tag.</param>
        /// <returns>Cloud placeholder state.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("cldapi.dll")]
        internal static partial uint CfGetPlaceholderStateFromAttributeTag(uint attributes, uint tag);
    }
}
