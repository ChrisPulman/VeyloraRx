// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;

namespace VeyloraRx.Windows;

/// <summary>Reads application icons and existing local thumbnails.</summary>
[System.Diagnostics.DebuggerDisplay("Windows icon calls")]
internal sealed unsafe class ApplicationIconApi : IApplicationIconApi
{
    /// <summary>Shared stock image for directory rows identified by the folder snapshot.</summary>
    internal const string FolderKey = "stock:folder";

    /// <summary>Fixed local drive type.</summary>
    private const int FixedDrive = 3;

    /// <summary>Drive root length.</summary>
    private const int RootLength = 3;

    /// <summary>Root slash offset.</summary>
    private const int SlashOffset = 2;

    /// <summary>Small icon dimension.</summary>
    private const int SmallPixels = 16;

    /// <summary>Native SHFILEINFO size excluding its pointer.</summary>
    private const int FileInfoBytes = 688;

    /// <summary>Largest native SHFILEINFO buffer size.</summary>
    private const int MaximumFileInfoBytes = 696;

    /// <summary>Window icon message.</summary>
    private const uint GetIconMessage = 0x007F;

    /// <summary>Abort hung, block reentrancy, and reject destroyed windows.</summary>
    private const uint TimeoutFlags = 0x23;

    /// <summary>Per probe timeout in milliseconds.</summary>
    private const uint TimeoutMilliseconds = 40;

    /// <summary>Fixed Windows utility paths and their system icon resources. Never interpret user-provided console XML.</summary>
    private static readonly Dictionary<string, (string File, int Index)> SystemIcons = new(StringComparer.OrdinalIgnoreCase)
    {
        [SystemFile("devmgmt.msc")] = (SystemFile("devmgr.dll"), 4),
        [SystemFile("services.msc")] = (SystemFile("filemgmt.dll"), 0),
        [SystemFile("eventvwr.msc")] = (SystemFile("miguiresource.dll"), 0),
        [SystemFile("diskmgmt.msc")] = (SystemFile("dmdskres.dll"), 0),
        [SystemFile("compmgmt.msc")] = (SystemFile("mycomput.dll"), 2),
        [SystemFile("certmgr.msc")] = (SystemFile("certmgr.dll"), 0),
        [SystemFile("certlm.msc")] = (SystemFile("certmgr.dll"), 0),
        [SystemFile("taskschd.msc")] = (SystemFile("miguiresource.dll"), 1),
        [SystemFile("resmon.exe")] = (SystemFile("wdc.dll"), -108),
    };

    /// <summary>Validates captured process and thread identity.</summary>
    private readonly WindowCatalog _catalog = new();

    /// <summary>Gets the host's fixed control ID to shell folder mapping.</summary>
    internal IReadOnlyDictionary<string, string>? ShellFolders { get; init; }

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public bool IsCurrent(WindowItem window) => _catalog.IsCurrent(window);

    /// <inheritdoc />
    public nint WindowIcon(nint window, int kind) => NativeMethods.SendMessageTimeoutW(window, GetIconMessage, (nuint)kind, 0, TimeoutFlags, TimeoutMilliseconds, out var icon) == 0 ? 0 : (nint)icon;

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public nint ClassIcon(nint window, int index) => NativeMethods.GetClassLongPtrW(window, index);

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public nint Copy(nint icon, int pixels) => NativeMethods.CopyImage(icon, 1, pixels, pixels, 0);

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public bool Release(nint icon) => ReleaseIcon(icon);

    /// <inheritdoc />
    public nint FileIcon(string path, int pixels)
    {
        if (path == FolderKey)
        {
            return FolderIcon(pixels);
        }

        if (path.StartsWith('.') && CachedThumbnail.Association(path) is not null)
        {
            return TypeIcon(path, pixels);
        }

        if (ShellFolders?.TryGetValue(path, out var folder) == true)
        {
            return PackageIcon(folder, pixels);
        }

        if (PackageCatalog.IsTarget(path))
        {
            return PackageIcon(path, pixels);
        }

        if (SystemIcons.TryGetValue(path, out var console))
        {
            return Extract(console.File, console.Index, pixels);
        }

        if (!IsLocalPath(path, out var attributes))
        {
            return 0;
        }

        return (attributes & FileAttributes.Directory) != 0 ? FolderIcon(pixels) : LocalFileIcon(Path.GetFullPath(path), attributes, pixels);
    }

    /// <summary>Reads an application icon from a validated AppsFolder item without launching it.</summary>
    /// <param name="path">Validated application parsing name.</param>
    /// <param name="pixels">Requested screen pixels.</param>
    /// <returns>An owned icon or zero.</returns>
    internal static nint PackageIcon(string path, int pixels)
    {
        using var apartment = new ShellApartment();
        nint item;
        fixed (char* name = &System.Runtime.InteropServices.MemoryMarshal.GetReference(path.AsSpan()))
        {
            _ = NativeMethods.SHParseDisplayName(name, 0, out item, 0, null);
        }

        if (item == 0)
        {
            return 0;
        }

        try
        {
            var info = stackalloc byte[MaximumFileInfoBytes];
            new Span<byte>(info, MaximumFileInfoBytes).Clear();
            var flags = 0x108U | (pixels <= SmallPixels ? 1U : 0U);
            _ = NativeMethods.SHGetFileInfoW((char*)item, 0, info, (uint)(sizeof(nint) + FileInfoBytes), flags);
            return *(nint*)info;
        }
        finally
        {
            System.Runtime.InteropServices.Marshal.FreeCoTaskMem(item);
        }
    }

    /// <summary>Reads the system folder resource without resolving a synthetic path or a shell extension.</summary>
    /// <param name="pixels">Requested size.</param>
    /// <returns>An owned handle or zero.</returns>
    internal static nint FolderIcon(int pixels)
    {
        const int Folder = 3;
        const int MaxPath = 260;
        const int HeaderSlots = 2;
        const int FixedBytes = (2 * sizeof(int)) + (MaxPath * sizeof(char));

        // The DWORD size occupies a pointer-sized slot before HICON, including the x64 padding.
        var size = FixedBytes + (HeaderSlots * sizeof(nint));
        var info = stackalloc byte[FixedBytes + (HeaderSlots * sizeof(long))];
        new Span<byte>(info, size).Clear();
        *(uint*)info = (uint)size;
        using var apartment = new ShellApartment();
        _ = NativeMethods.SHGetStockIconInfo(Folder, 0x100U | (pixels <= SmallPixels ? 1U : 0U), info);
        return FolderOrFallback(((nint*)info)[1], pixels);
    }

    /// <summary>Uses the local folder resource when the shell image list is unavailable.</summary>
    /// <param name="icon">Owned stock icon, or zero if unavailable.</param>
    /// <param name="pixels">Requested size.</param>
    /// <returns>The original handle or the result of local resource extraction.</returns>
    internal static nint FolderOrFallback(nint icon, int pixels)
    {
        const int FolderResource = 3;
        return icon != 0 ? icon : Extract(SystemFile("shell32.dll"), FolderResource, pixels);
    }

    /// <summary>Gets an association icon without resolving a real file.</summary>
    /// <param name="extension">The extension.</param>
    /// <param name="pixels">Requested size.</param>
    /// <returns>An owned icon.</returns>
    internal static nint TypeIcon(ReadOnlySpan<char> extension, int pixels)
    {
        // USEFILEATTRIBUTES avoids shell extensions, remote shortcut targets,
        // and icon handlers. The fallback is the registered file type icon.
        var info = stackalloc byte[MaximumFileInfoBytes];
        new Span<byte>(info, MaximumFileInfoBytes).Clear();
        var flags = 0x110U | (pixels <= SmallPixels ? 1U : 0U);
        const int Capacity = 260;
        const string Prefix = "file";
        Span<char> fileName = stackalloc char[Capacity];
        if (!extension.TryCopyTo(fileName[Prefix.Length..^1]))
        {
            return FileOrFallback(0, pixels);
        }

        Prefix.CopyTo(fileName);
        fileName[Prefix.Length + extension.Length] = '\0';
        fixed (char* name = fileName)
        {
            _ = NativeMethods.SHGetFileInfoW(name, 0x80U, info, (uint)(sizeof(nint) + FileInfoBytes), flags);
        }

        return FileOrFallback(*(nint*)info, pixels);
    }

    /// <summary>Uses Windows' generic document resource when the shell cannot supply a type image.</summary>
    /// <param name="icon">Owned association icon, or zero if unavailable.</param>
    /// <param name="pixels">Requested size.</param>
    /// <returns>The association icon or the owned generic document icon.</returns>
    internal static nint FileOrFallback(nint icon, int pixels) =>
        icon != 0 ? icon : Extract(SystemFile("shell32.dll"), 0, pixels);

    /// <summary>Uses the registered document icon when no cached thumbnail is available.</summary>
    /// <param name="thumbnail">Owned thumbnail icon or zero.</param>
    /// <param name="extension">Original file suffix.</param>
    /// <param name="pixels">Requested size.</param>
    /// <returns>Owned icon or zero.</returns>
    internal static nint ThumbnailOrType(nint thumbnail, ReadOnlySpan<char> extension, int pixels)
    {
        if (thumbnail != 0)
        {
            return thumbnail;
        }

        using var apartment = new ShellApartment();
        return TypeIcon(extension, pixels);
    }

    /// <summary>Identifies supported resource containers.</summary>
    /// <param name="path">The local file.</param>
    /// <returns>Whether extractable.</returns>
    internal static bool IsResource(string path)
    {
        var extension = Path.GetExtension(path.AsSpan());
        return extension.Equals(".exe", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".dll", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".ico", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Extracts an icon resource as data.</summary>
    /// <param name="path">Validated local path.</param>
    /// <param name="index">Resource index.</param>
    /// <param name="pixels">Requested dimension.</param>
    /// <returns>Owned icon or zero.</returns>
    internal static nint Extract(string path, int index, int pixels)
    {
        var count = NativeMethods.PrivateExtractIconsW(path, index, pixels, pixels, out var icon, out _, 1, 0);
        return OwnExtracted(count, icon, ReleaseIcon);
    }

    /// <summary>Validates native extraction and cleans partially returned handles.</summary>
    /// <param name="count">Native result.</param>
    /// <param name="icon">Returned handle.</param>
    /// <param name="release">Release boundary.</param>
    /// <returns>Owned icon or zero.</returns>
    internal static nint OwnExtracted(uint count, nint icon, Func<nint, bool> release)
    {
        if (count == 1 && icon != 0)
        {
            return icon;
        }

        if (icon != 0)
        {
            _ = release(icon);
        }

        return 0;
    }

    /// <summary>Checks a local fixed drive path without following reparse points.</summary>
    /// <param name="path">The candidate path.</param>
    /// <returns>Whether safe for local resource lookup.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool IsLocalPath(string path) => IsLocalPath(path, out _);

    /// <summary>Extracts an application or association icon after local validation.</summary>
    /// <param name="path">Verified absolute file path.</param>
    /// <param name="attributes">Validated file attributes.</param>
    /// <param name="pixels">Requested icon size.</param>
    /// <returns>An owned icon or zero.</returns>
    private static nint LocalFileIcon(string path, FileAttributes attributes, int pixels)
    {
        var extension = Path.GetExtension(path.AsSpan());
        var resource = path;
        var resourceIndex = 0;
        if (extension.Equals(".lnk", StringComparison.OrdinalIgnoreCase))
        {
            resource = Environment.ExpandEnvironmentVariables(ShortcutIcon.Read(path, out resourceIndex));
        }

        if (IsResource(resource) && IsLocalPath(resource))
        {
            var icon = Extract(Path.GetFullPath(resource), resourceIndex, pixels);
            if (icon != 0)
            {
                return icon;
            }
        }

        var thumbnail = CachedThumbnail.Eligible(extension, attributes, pixels) ? CachedThumbnail.Read(path, pixels) : 0;
        return ThumbnailOrType(thumbnail, extension, pixels);
    }

    /// <summary>Retains verified attributes for the icon request.</summary>
    /// <param name="path">Local file or directory.</param>
    /// <param name="attributes">Attributes of the verified leaf.</param>
    /// <returns>Whether the path can be read locally.</returns>
    private static bool IsLocalPath(string path, out FileAttributes attributes)
    {
        attributes = default;
        if (!HasLocalSyntax(path))
        {
            return false;
        }

        var root = stackalloc char[RootLength + 1];
        path.AsSpan(0, RootLength).CopyTo(new(root, RootLength));
        root[RootLength] = '\0';
        if (NativeMethods.GetDriveTypeW(root) != FixedDrive)
        {
            return false;
        }

        try
        {
            return HasNoReparsePoints(Path.GetFullPath(path), out attributes);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    /// <summary>Resolves a fixed system resource once when building the console icon table.</summary>
    /// <param name="file">Installed file name.</param>
    /// <returns>Absolute local system path.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string SystemFile(string file) => Path.Combine(Environment.SystemDirectory, file);

    /// <summary>Rejects device, relative, stream, and UNC paths.</summary>
    /// <param name="path">The candidate.</param>
    /// <returns>Whether local syntax.</returns>
    private static bool HasLocalSyntax(string path) => !string.IsNullOrWhiteSpace(path) && path.Length >= RootLength
        && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[SlashOffset] == '\\' && !path.AsSpan(SlashOffset).Contains(':');

    /// <summary>Releases a native icon.</summary>
    /// <param name="icon">Owned icon.</param>
    /// <returns>Whether destroyed.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool ReleaseIcon(nint icon) => NativeMethods.DestroyIcon(icon) != 0;

    /// <summary>Checks ancestors before examining a child path.</summary>
    /// <param name="path">The full path.</param>
    /// <param name="attributes">Attributes of the verified leaf.</param>
    /// <returns>Whether every component is ordinary.</returns>
    private static bool HasNoReparsePoints(string path, out FileAttributes attributes)
    {
        const int ShortPath = 260;
        const string Extended = @"\\?\";
        var prefix = path.Length < ShortPath ? string.Empty : Extended;
        var length = prefix.Length + path.Length;
        char[]? lease = null;
        Span<char> buffer = length < ShortPath ? stackalloc char[ShortPath] : (lease = ArrayPool<char>.Shared.Rent(length + 1));
        try
        {
            prefix.CopyTo(buffer);
            path.CopyTo(buffer[prefix.Length..]);
            buffer[length] = '\0';
            fixed (char* start = buffer)
            {
                return CheckComponents(start, prefix.Length + RootLength, length, out attributes);
            }
        }
        finally
        {
            if (lease is not null)
            {
                buffer[..length].Clear();
                ArrayPool<char>.Shared.Return(lease);
            }
        }
    }

    /// <summary>Temporarily terminates each parent without allocating substrings.</summary>
    /// <param name="path">Private writable path buffer.</param>
    /// <param name="offset">First character after the root.</param>
    /// <param name="length">Path length excluding the terminator.</param>
    /// <param name="attributes">Leaf attributes when valid.</param>
    /// <returns>Whether all components were accessible without following a reparse point.</returns>
    private static bool CheckComponents(char* path, int offset, int length, out FileAttributes attributes)
    {
        attributes = default;
        for (var index = offset; index < length; index++)
        {
            if (path[index] != '\\')
            {
                continue;
            }

            path[index] = '\0';
            var parent = NativeMethods.GetFileAttributesW(path);

            // INVALID_FILE_ATTRIBUTES sets every bit, including ReparsePoint.
            if ((parent & CachedThumbnail.SkipPath) != 0)
            {
                return false;
            }

            path[index] = '\\';
        }

        attributes = NativeMethods.GetFileAttributesW(path);
        return (attributes & CachedThumbnail.SkipPath) == 0;
    }
}
