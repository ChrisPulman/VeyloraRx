// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace VeyloraRx.Windows;

/// <summary>Reads cached Shell synchronization properties without opening file contents.</summary>
public static unsafe partial class ShellSync
{
    /// <summary>Reads only fast properties, accepting partially available stores.</summary>
    private const uint StoreFlags = 0x00000008 | 0x00000040;

    /// <summary>Reads raw transfer and placeholder flags; unavailable properties are zero.</summary>
    /// <param name="path">The file system path.</param>
    /// <returns>Raw System.SyncTransferStatus and System.FilePlaceholderStatus values.</returns>
    public static (uint Transfer, uint Placeholder) Read(string path)
    {
        using var apartment = new ShellApartment();
        var iid = new Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99");
        nint store = 0;
        int status;
        fixed (char* name = path)
        {
            status = NativeMethods.SHGetPropertyStoreFromParsingName(name, 0, StoreFlags, &iid, &store);
        }

        return CompleteRead(status, store);
    }

    /// <summary>Consumes an owned property store, including stores returned with an error.</summary>
    /// <param name="status">The acquisition HRESULT.</param>
    /// <param name="store">The owned IPropertyStore pointer.</param>
    /// <returns>Available raw flags.</returns>
    internal static (uint Transfer, uint Placeholder) CompleteRead(int status, nint store)
    {
        if (store == 0)
        {
            return default;
        }

        try
        {
            if (status < 0)
            {
                return default;
            }

            const uint transferId = 103;
            const uint placeholderId = 2;
            return (ReadValue(store, new("fceff153-e839-4cf3-a9e7-ea22832094b8"), transferId), ReadValue(store, new("b2f9b9d6-fec4-4dd5-94d7-8957488c807b"), placeholderId));
        }
        finally
        {
            _ = ((delegate* unmanaged[Stdcall]<nint, uint>)(*(nint**)store)[2])(store);
        }
    }

    /// <summary>Reads a VT_UI4 property and always clears the native PROPVARIANT.</summary>
    /// <param name="store">The property store.</param>
    /// <param name="format">Property format identifier.</param>
    /// <param name="id">Property identifier.</param>
    /// <returns>The unsigned value, or zero.</returns>
    private static uint ReadValue(nint store, Guid format, uint id)
    {
        const int keySize = 20;
        const int variantSize = 24;
        const int valueOffset = 8;
        const ushort unsignedType = 19;
        var key = stackalloc byte[keySize];
        *(Guid*)key = format;
        *(uint*)(key + sizeof(Guid)) = id;
        var value = stackalloc byte[variantSize];
        new Span<byte>(value, variantSize).Clear();
        try
        {
            var status = ((delegate* unmanaged[Stdcall]<nint, byte*, byte*, int>)(*(nint**)store)[5])(store, key, value);
            return status >= 0 && *(ushort*)value == unsignedType ? *(uint*)(value + valueOffset) : 0;
        }
        finally
        {
            _ = NativeMethods.PropVariantClear(value);
        }
    }

    /// <summary>Native metadata calls with explicit unmanaged ABI.</summary>
    private static partial class NativeMethods
    {
        /// <summary>Acquires the cached property store.</summary>
        /// <param name="path">Parsing name.</param>
        /// <param name="context">Optional bind context.</param>
        /// <param name="flags">Property store flags.</param>
        /// <param name="iid">Requested interface.</param>
        /// <param name="store">Owned result.</param>
        /// <returns>The HRESULT.</returns>
        [LibraryImport("shell32.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial int SHGetPropertyStoreFromParsingName(char* path, nint context, uint flags, Guid* iid, nint* store);

        /// <summary>Clears a native property value.</summary>
        /// <param name="value">PROPVARIANT pointer.</param>
        /// <returns>The HRESULT.</returns>
        [LibraryImport("ole32.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial int PropVariantClear(byte* value);
    }
}
