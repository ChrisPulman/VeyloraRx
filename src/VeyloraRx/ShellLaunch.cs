// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace VeyloraRx;

/// <summary>Hands one absolute path to Windows without opening a modal error dialog.</summary>
internal static class ShellLaunch
{
    /// <summary>Opens an app, file, shortcut or directory through the default verb.</summary>
    /// <param name="owner">Shell owner window.</param>
    /// <param name="file">Validated, fully qualified target.</param>
    /// <returns>Nonzero when Windows accepted the handoff.</returns>
    internal static unsafe int Open(nint owner, string file)
    {
        const uint NoErrorUi = 0x400;
        const int ShowNormal = 1;
        fixed (char* target = file.AsSpan())
        {
            var request = new ExecuteInfo { Size = (uint)sizeof(ExecuteInfo), Mask = NoErrorUi, Owner = owner, File = (nint)target, Show = ShowNormal };

            return NativeMethods.ShellExecuteEx(&request);
        }
    }

    /// <summary>Native SHELLEXECUTEINFOW on 64-bit Windows, with optional arguments left zero-initialized.</summary>
    [StructLayout(LayoutKind.Sequential, Size = 112)]
    internal readonly record struct ExecuteInfo
    {
        /// <summary>Gets the native structure size.</summary>
        internal uint Size { get; init; }

        /// <summary>Gets the shell operation flags.</summary>
        internal uint Mask { get; init; }

        /// <summary>Gets the parent window.</summary>
        internal nint Owner { get; init; }

        /// <summary>Gets the requested verb. Null selects the registered default.</summary>
        internal nint Verb { get; init; }

        /// <summary>Gets the file name pinned for this call.</summary>
        internal nint File { get; init; }

        /// <summary>Gets the optional parameters.</summary>
        internal nint Parameters { get; init; }

        /// <summary>Gets the optional working directory.</summary>
        internal nint Directory { get; init; }

        /// <summary>Gets the requested window state.</summary>
        internal int Show { get; init; }
    }
}
