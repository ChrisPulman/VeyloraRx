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
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static int Open(nint owner, string file) => Execute(owner, file, null, 0);

    /// <summary>Invokes the registered Properties command without falling back to opening the item.</summary>
    /// <param name="owner">Owning shell surface.</param>
    /// <param name="file">Selected absolute path.</param>
    /// <returns>Nonzero when Windows accepted the request.</returns>
    internal static int Properties(nint owner, string file)
    {
        const uint InvokeIdList = 0x0000000C;
        return Execute(owner, file, "properties", InvokeIdList);
    }

    /// <summary>Runs the Windows app chooser without requesting association registration.</summary>
    /// <param name="owner">Owning browser window.</param>
    /// <param name="file">Validated absolute file path.</param>
    /// <param name="choose">Synchronous shell dialog entry point.</param>
    /// <returns>Shell HRESULT including cancellation.</returns>
    internal static unsafe int OpenWith(nint owner, string file, Func<nint, nint, int> choose)
    {
        const uint ExecuteFile = 0x4;
        fixed (char* target = file.AsSpan())
        {
            var request = new OpenAsInfo { File = (nint)target, Flags = ExecuteFile };
            return choose(owner, (nint)(&request));
        }
    }

    /// <summary>Passes the fixed action and selected path in separate pinned fields.</summary>
    /// <param name="owner">Owning window.</param>
    /// <param name="file">Path, never a command line.</param>
    /// <param name="verb">Shell action or null for the registered default.</param>
    /// <param name="flags">Additional execution flags.</param>
    /// <returns>Native handoff result.</returns>
    private static unsafe int Execute(nint owner, string file, string? verb, uint flags)
    {
        const uint NoErrorUi = 0x400;
        const int ShowNormal = 1;
        ArgumentException.ThrowIfNullOrWhiteSpace(file);
        fixed (char* action = verb.AsSpan(), target = file.AsSpan())
        {
            var request = new ExecuteInfo { Size = (uint)sizeof(ExecuteInfo), Mask = NoErrorUi | flags, Owner = owner, Verb = (nint)action, File = (nint)target, Show = ShowNormal };

            return NativeMethods.ShellExecuteEx(&request);
        }
    }

    /// <summary>Native OPENASINFO with no class override.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal readonly record struct OpenAsInfo
    {
        /// <summary>Gets the pinned UTF-16 path.</summary>
        internal nint File { get; init; }

        /// <summary>Gets the optional file class.</summary>
        internal nint ClassName { get; init; }

        /// <summary>Gets the chooser options.</summary>
        internal uint Flags { get; init; }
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
