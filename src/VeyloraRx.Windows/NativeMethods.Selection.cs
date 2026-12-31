// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace VeyloraRx.Windows;

/// <summary>Shell folder selection operations.</summary>
internal static partial class NativeMethods
{
    /// <summary>Opens an Explorer window and highlights the specified items.</summary>
    /// <param name="folder">Absolute folder or single-item PIDL.</param>
    /// <param name="count">Number of children.</param>
    /// <param name="items">Array of relative child identifiers.</param>
    /// <param name="flags">Selection flags.</param>
    /// <returns>Shell HRESULT.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("shell32.dll")]
    internal static partial int SHOpenFolderAndSelectItems(nint folder, uint count, nint items, uint flags);

    /// <summary>Creates a native shell data object from one parent and its children.</summary>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("shell32.dll")]
    internal static partial int SHCreateDataObject(nint folder, uint count, nint items, nint inner, in Guid iid, out nint data);

    /// <summary>Displays the merged Windows property sheet.</summary>
    /// <param name="data">Borrowed shell data object.</param>
    /// <param name="flags">Reserved, must be zero.</param>
    /// <returns>Shell HRESULT.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("shell32.dll")]
    internal static partial int SHMultiFileProperties(nint data, uint flags);

    /// <summary>Checks the shell parent before using a relative child identifier.</summary>
    /// <param name="folder">Absolute parent.</param>
    /// <param name="item">Absolute child.</param>
    /// <param name="immediate">Nonzero to require an immediate child.</param>
    /// <returns>Nonzero if the relationship holds.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("shell32.dll")]
    internal static partial int ILIsParent(nint folder, nint item, int immediate);

    /// <summary>Locates the final child in a live PIDL.</summary>
    /// <param name="item">Absolute identifier.</param>
    /// <returns>A pointer borrowed from the supplied item.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("shell32.dll")]
    internal static partial nint ILFindLastID(nint item);
}
