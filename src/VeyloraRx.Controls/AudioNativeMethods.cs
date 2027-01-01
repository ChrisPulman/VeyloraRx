// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace VeyloraRx.Controls;

/// <summary>Blittable Windows COM entry points.</summary>
internal static partial class NativeMethods
{
    /// <summary>Initializes COM.</summary>
    /// <param name="reserved">Reserved null pointer.</param>
    /// <param name="apartment">COINIT_MULTITHREADED.</param>
    /// <returns>The HRESULT.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("ole32.dll")]
    internal static partial int CoInitializeEx(nint reserved, uint apartment);

    /// <summary>Balances COM initialization.</summary>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("ole32.dll")]
    internal static partial void CoUninitialize();

    /// <summary>Creates a native COM instance.</summary>
    /// <param name="clsid">The class identity.</param>
    /// <param name="outer">Null aggregation pointer.</param>
    /// <param name="context">The class context.</param>
    /// <param name="iid">The interface identity.</param>
    /// <param name="result">The owned interface.</param>
    /// <returns>The HRESULT.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("ole32.dll")]
    internal static unsafe partial int CoCreateInstance(Guid* clsid, nint outer, uint context, Guid* iid, nint* result);

    /// <summary>Frees native task memory.</summary>
    /// <param name="pointer">The optional allocation.</param>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("ole32.dll")]
    internal static partial void CoTaskMemFree(nint pointer);
}
