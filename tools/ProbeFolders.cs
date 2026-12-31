// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:project ../src/VeyloraRx.Controls/VeyloraRx.Controls.csproj
#:property TargetFramework=net11.0-windows
#:property PublishAot=true
#:property AllowUnsafeBlocks=true

using System.Runtime.InteropServices;
using VeyloraRx.Controls;
using VeyloraRx.Tools;

var output = Console.Out;

var resolved = 0;

var total = 0;

output.WriteLine($"Windows {Environment.OSVersion.Version}, {RuntimeInformation.ProcessArchitecture}");

Marshal.ThrowExceptionForHR(NativeMethods.CoInitializeEx(0, 0));

try
{
    foreach (var item in SystemControls.Items)
    {
        if (!item.Target.StartsWith("shell:", StringComparison.Ordinal))
        {
            continue;
        }

        total++;
        var hr = NativeMethods.SHParseDisplayName(item.Target, 0, out var list, 0, 0);
        var success = hr >= 0 && list != 0;
        Marshal.FreeCoTaskMem(list);
        if (success)
        {
            resolved++;
        }

        output.WriteLine($"{item.Id}  resolved={success}  HRESULT=0x{hr:X8}");
    }
}
finally
{
    NativeMethods.CoUninitialize();
}

output.WriteLine($"{resolved}/{total} Windows shell destinations resolved.");

return total != 0 && resolved == total ? 0 : 1;

namespace VeyloraRx.Tools
{
    /// <summary>Resolves registered shell names without activating any application or enumerating content.</summary>
    internal static partial class NativeMethods
    {
        /// <summary>Initializes the probe's COM apartment.</summary>
        /// <param name="reserved">Reserved pointer.</param>
        /// <param name="mode">Apartment type.</param>
        /// <returns>The native status.</returns>
        [LibraryImport("ole32.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial int CoInitializeEx(nint reserved, uint mode);

        /// <summary>Balances successful initialization.</summary>
        [LibraryImport("ole32.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial void CoUninitialize();

        /// <summary>Resolves one shell namespace item.</summary>
        /// <param name="name">Fixed folder name.</param>
        /// <param name="context">Optional bind context.</param>
        /// <param name="list">Caller-owned item identifier list.</param>
        /// <param name="flags">Requested attributes.</param>
        /// <param name="attributes">Optional attribute destination.</param>
        /// <returns>The native status.</returns>
        [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial int SHParseDisplayName(string name, nint context, out nint list, uint flags, nint attributes);
    }
}
