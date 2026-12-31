// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace VeyloraRx.Controls;

/// <summary>Direct Windows API bindings.</summary>
internal static partial class NativeMethods
{
    /// <summary>Queries whether a modifier key is held.</summary>
    /// <param name="virtualKey">The virtual key.</param>
    /// <returns>The native key state.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("user32.dll", EntryPoint = "GetAsyncKeyState")]
    internal static partial short GetAsyncKeyState(int virtualKey);

    /// <summary>Opens a Windows shell destination.</summary>
    /// <param name="window">The owner window.</param>
    /// <param name="operation">The shell operation.</param>
    /// <param name="file">The destination.</param>
    /// <param name="parameters">The parameters.</param>
    /// <param name="directory">The working directory.</param>
    /// <param name="showCommand">The window visibility.</param>
    /// <returns>The shell status.</returns>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("shell32.dll", EntryPoint = "ShellExecuteW")]
    internal static partial nint ShellExecute(nint window, nint operation, nint file, nint parameters, nint directory, int showCommand);

    /// <summary>Sends a keyboard event.</summary>
    /// <param name="virtualKey">The key.</param>
    /// <param name="scanCode">The scan code.</param>
    /// <param name="flags">The key flags.</param>
    /// <param name="extraInfo">The extra information.</param>
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("user32.dll", EntryPoint = "keybd_event")]
    internal static partial void KeyboardEvent(byte virtualKey, byte scanCode, uint flags, nuint extraInfo);
}
