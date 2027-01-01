// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace VeyloraRx.Windows;

/// <summary>Source generated, nonexecuting native icon imports.</summary>
internal static unsafe partial class NativeMethods
{
    /// <summary>Queries an icon with a deadline.</summary>
    /// <param name="window">Window handle.</param>
    /// <param name="message">Message.</param>
    /// <param name="word">Selector.</param>
    /// <param name="value">Parameter.</param>
    /// <param name="flags">Timeout flags.</param>
    /// <param name="timeout">Deadline.</param>
    /// <param name="result">Message result.</param>
    /// <returns>Success status.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("user32.dll")]
    internal static partial nint SendMessageTimeoutW(nint window, uint message, nuint word, nint value, uint flags, uint timeout, out nuint result);

    /// <summary>Gets a class icon.</summary>
    /// <param name="window">Window handle.</param>
    /// <param name="index">Class field.</param>
    /// <returns>Borrowed handle.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("user32.dll")]
    internal static partial nint GetClassLongPtrW(nint window, int index);

    /// <summary>Copies an icon.</summary>
    /// <param name="image">Source handle.</param>
    /// <param name="kind">Image type.</param>
    /// <param name="width">Width.</param>
    /// <param name="height">Height.</param>
    /// <param name="flags">Copy flags.</param>
    /// <returns>Owned handle.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("user32.dll")]
    internal static partial nint CopyImage(nint image, uint kind, int width, int height, uint flags);

    /// <summary>Destroys an owned icon.</summary>
    /// <param name="icon">The owned icon.</param>
    /// <returns>Success status.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("user32.dll")]
    internal static partial int DestroyIcon(nint icon);

    /// <summary>Extracts a resource as data.</summary>
    /// <param name="path">Local resource path.</param>
    /// <param name="index">Resource index.</param>
    /// <param name="width">Width.</param>
    /// <param name="height">Height.</param>
    /// <param name="icon">Owned icon.</param>
    /// <param name="identity">Resource identity.</param>
    /// <param name="count">Requested count.</param>
    /// <param name="flags">Extraction flags.</param>
    /// <returns>Extracted count.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial uint PrivateExtractIconsW(string path, int index, int width, int height, out nint icon, out uint identity, uint count, uint flags);

    /// <summary>Identifies a drive without accessing files.</summary>
    /// <param name="root">The drive root.</param>
    /// <returns>Drive type.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("kernel32.dll")]
    internal static partial uint GetDriveTypeW(char* root);

    /// <summary>Reads attributes from a temporary null-terminated path.</summary>
    /// <param name="path">Local path or ancestor.</param>
    /// <returns>Attributes, or all bits set on failure.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("kernel32.dll")]
    internal static partial FileAttributes GetFileAttributesW(char* path);

    /// <summary>Requests an owned Windows stock icon.</summary>
    /// <param name="id">Windows stock icon identifier.</param>
    /// <param name="flags">Size and handle options.</param>
    /// <param name="info">Native SHSTOCKICONINFO with its size initialized.</param>
    /// <returns>The HRESULT.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("shell32.dll")]
    internal static partial int SHGetStockIconInfo(int id, uint flags, byte* info);

    /// <summary>Reads an association icon.</summary>
    /// <param name="path">Synthetic file name.</param>
    /// <param name="attributes">Synthetic attributes.</param>
    /// <param name="info">Native buffer.</param>
    /// <param name="size">Buffer size.</param>
    /// <param name="flags">Query flags.</param>
    /// <returns>Success status.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("shell32.dll")]
    internal static partial nuint SHGetFileInfoW(char* path, uint attributes, byte* info, uint size, uint flags);

    /// <summary>Creates an owned absolute shell item identifier list.</summary>
    /// <param name="name">The parsing name.</param>
    /// <param name="context">Optional binding context.</param>
    /// <param name="item">The item identifier list.</param>
    /// <param name="requested">Requested attributes.</param>
    /// <param name="attributes">Optional attribute output.</param>
    /// <returns>The HRESULT.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("shell32.dll")]
    internal static partial int SHParseDisplayName(char* name, nint context, out nint item, uint requested, uint* attributes);

    /// <summary>Obtains the current user's virtual folder.</summary>
    /// <param name="folder">Known folder identifier.</param>
    /// <param name="flags">Known folder options.</param>
    /// <param name="token">User handle or zero.</param>
    /// <param name="iid">IShellItem identifier.</param>
    /// <param name="result">Owned interface.</param>
    /// <returns>The HRESULT.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("shell32.dll")]
    internal static partial int SHGetKnownFolderItem(Guid* folder, uint flags, nint token, Guid* iid, nint* result);
}
