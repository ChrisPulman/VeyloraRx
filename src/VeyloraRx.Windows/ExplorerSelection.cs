// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace VeyloraRx.Windows;

/// <summary>Resolves physical paths to shell item identifiers on a worker thread.</summary>
internal static class ExplorerSelection
{
    /// <summary>Opens one parent with its selected children. The caller handles location fallback.</summary>
    /// <param name="paths">Captured paths in display order.</param>
    /// <param name="select">Windows folder selection operation.</param>
    /// <param name="token">Desktop shutdown.</param>
    /// <returns>Whether the shell accepted the complete selection.</returns>
    internal static bool Open(ReadOnlySpan<string> paths, Func<nint, uint, nint, uint, int> select, CancellationToken token)
    {
        const int Limit = 1024;
        if (paths.Length is 0 or > Limit || Path.GetDirectoryName(paths[0]) is not { } parent)
        {
            return false;
        }

        using var apartment = new ShellApartment();
        var single = paths.Length == 1;
        var folder = Parse(single ? paths[0] : parent);
        if (folder == 0)
        {
            return false;
        }

        try
        {
            return Select(folder, single ? [] : paths, select, token);
        }
        finally
        {
            Marshal.FreeCoTaskMem(folder);
        }
    }

    /// <summary>Builds the shell item list and requests one merged property sheet on a multithreaded COM worker.</summary>
    /// <param name="paths">Selected paths in display order.</param>
    /// <param name="show">Native property sheet entry point.</param>
    /// <param name="token">Shutdown signal.</param>
    /// <returns>Whether Windows accepted the whole selection.</returns>
    internal static bool Properties(string[] paths, Func<nint, uint, int> show, CancellationToken token)
    {
        return Open(paths, Present, token);

        int Present(nint folder, uint count, nint items, uint _)
        {
            var iid = new Guid("0000010E-0000-0000-C000-000000000046");
            var status = NativeMethods.SHCreateDataObject(folder, count, items, 0, in iid, out var data);
            return ShowData(status, data, show);
        }
    }

    /// <summary>Releases the returned IDataObject on the thread that requested it.</summary>
    /// <param name="status">Data object creation result.</param>
    /// <param name="data">Owned data object on success.</param>
    /// <param name="show">Native property sheet entry point.</param>
    /// <returns>Creation or display HRESULT.</returns>
    internal static int ShowData(int status, nint data, Func<nint, uint, int> show)
    {
        if (status != 0)
        {
            return status;
        }

        try
        {
            return show(data, 0);
        }
        finally
        {
            _ = Marshal.Release(data);
        }
    }

    /// <summary>Keeps absolute identifiers alive while the shell reads the borrowed child array.</summary>
    /// <param name="folder">Absolute folder or single entry.</param>
    /// <param name="paths">Paths to turn into immediate children.</param>
    /// <param name="select">Shell selection API.</param>
    /// <param name="token">Desktop shutdown.</param>
    /// <returns>Whether selection succeeded.</returns>
    private static unsafe bool Select(nint folder, ReadOnlySpan<string> paths, Func<nint, uint, nint, uint, int> select, CancellationToken token)
    {
        const int StackLimit = 32;
        var count = paths.Length;
        var length = count + count;
        Span<nint> storage = count <= StackLimit ? stackalloc nint[length] : new nint[length];
        var owned = storage[..count];
        var children = storage[count..];
        owned.Clear();
        try
        {
            for (var index = 0; index < count; index++)
            {
                if (token.IsCancellationRequested)
                {
                    return false;
                }

                var item = Parse(paths[index]);
                owned[index] = item;
                if (item == 0 || NativeMethods.ILIsParent(folder, item, 1) == 0)
                {
                    return false;
                }

                children[index] = NativeMethods.ILFindLastID(item);
            }

            fixed (nint* items = children)
            {
                return !token.IsCancellationRequested && select(folder, (uint)count, (nint)items, 0) == 0;
            }
        }
        finally
        {
            foreach (var item in owned)
            {
                Marshal.FreeCoTaskMem(item);
            }
        }
    }

    /// <summary>Creates an absolute PIDL owned by the caller.</summary>
    /// <param name="path">File system path.</param>
    /// <returns>Allocated shell identifier or zero on failure.</returns>
    private static unsafe nint Parse(string path)
    {
        if (!Path.IsPathFullyQualified(path) || path.Contains('\0'))
        {
            return 0;
        }

        fixed (char* name = path.AsSpan())
        {
            _ = NativeMethods.SHParseDisplayName(name, 0, out var item, 0, null);
            return item;
        }
    }
}
