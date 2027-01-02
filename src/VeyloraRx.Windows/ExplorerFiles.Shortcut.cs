// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace VeyloraRx.Windows;

/// <summary>Creates native file references without invoking the selected item.</summary>
public static partial class ExplorerFiles
{
    /// <summary>Writes a new shortcut in the chosen folder through the Windows shell link implementation.</summary>
    /// <param name="source">Selected file or directory.</param>
    /// <param name="directory">Loaded destination folder.</param>
    /// <param name="token">Transfer cancellation.</param>
    /// <exception cref="IOException">The destination is occupied or Windows cannot save the shortcut.</exception>
    internal static unsafe void CreateShortcut(string source, string directory, CancellationToken token)
    {
        const int SetPath = 20;
        const uint InProcess = 1;
        token.ThrowIfCancellationRequested();
        var path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(source));
        var destination = $"{Destination(path, directory)} - Shortcut.lnk";
        _ = File.GetAttributes(path);
        if (Path.Exists(destination))
        {
            throw new IOException("A shortcut with this name already exists.");
        }

        using var apartment = new ShellApartment();
        var shellLink = new Guid("00021401-0000-0000-C000-000000000046");
        var wideLink = new Guid("000214F9-0000-0000-C000-000000000046");
        CheckShortcutResult(NativeMethods.CoCreateInstance(in shellLink, 0, InProcess, in wideLink, out var link));
        try
        {
            var methods = *(nint**)link;
            fixed (char* target = path.AsSpan())
            {
                CheckShortcutResult(((delegate* unmanaged[Stdcall]<nint, char*, int>)methods[SetPath])(link, target));
            }

            var staging = Path.Join(Path.GetDirectoryName(destination), NewStagingName());
            token.ThrowIfCancellationRequested();
            SaveShortcut(link, staging);
            PublishCopy(staging, destination, token);
        }
        finally
        {
            _ = Marshal.Release(link);
        }
    }

    /// <summary>Translates shell failures into ordinary transfer errors.</summary>
    /// <param name="result">COM status.</param>
    /// <exception cref="IOException">The shell refused a shortcut operation.</exception>
    internal static void CheckShortcutResult(int result)
    {
        if (result < 0)
        {
            throw new IOException($"Windows could not create the shortcut (0x{result:X8}).", result);
        }
    }

    /// <summary>Serializes IPersistStream to an exclusively created sibling and releases it before publication.</summary>
    /// <param name="link">Borrowed IShellLinkW reference.</param>
    /// <param name="staging">Unique partial file path.</param>
    private static unsafe void SaveShortcut(nint link, string staging)
    {
        const uint WriteExclusive = 0x11;
        const int Save = 6;
        const int Commit = 8;
        var persistId = new Guid("00000109-0000-0000-C000-000000000046");
        CheckShortcutResult(Marshal.QueryInterface(link, in persistId, out var persist));
        try
        {
            CheckShortcutResult(SHCreateStreamOnFileEx(staging, WriteExclusive, 0, 1, 0, out var stream));
            try
            {
                var serializer = *(nint**)persist;
                CheckShortcutResult(((delegate* unmanaged[Stdcall]<nint, nint, int, int>)serializer[Save])(persist, stream, 1));
                var output = *(nint**)stream;
                CheckShortcutResult(((delegate* unmanaged[Stdcall]<nint, uint, int>)output[Commit])(stream, 0));
            }
            finally
            {
                _ = Marshal.Release(stream);
            }
        }
        finally
        {
            _ = Marshal.Release(persist);
        }
    }

    /// <summary>Opens a native stream with fail-if-present creation semantics.</summary>
    /// <param name="path">Staging path.</param>
    /// <param name="mode">Storage mode.</param>
    /// <param name="attributes">File attributes.</param>
    /// <param name="create">Create a new file.</param>
    /// <param name="template">Reserved null pointer.</param>
    /// <param name="stream">Owned IStream.</param>
    /// <returns>Shell status.</returns>
    [LibraryImport("shlwapi.dll", StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int SHCreateStreamOnFileEx(string path, uint mode, uint attributes, int create, nint template, out nint stream);
}
