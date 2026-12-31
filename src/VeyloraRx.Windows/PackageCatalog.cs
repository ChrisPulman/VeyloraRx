// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Runtime.InteropServices;

namespace VeyloraRx.Windows;

/// <summary>Reads the current user's AppsFolder without invoking any item or loading a managed COM wrapper.</summary>
internal static unsafe class PackageCatalog
{
    /// <summary>The only shell namespace admitted for packaged launcher results.</summary>
    internal const string Prefix = @"shell:AppsFolder\";

    /// <summary>Slot following the three IUnknown methods.</summary>
    private const int FirstMethod = 3;

    /// <summary>Bounds a single pass through Windows applications and shortcuts.</summary>
    private const int ItemLimit = 8192;

    /// <summary>Allowed package and app name characters.</summary>
    private static readonly SearchValues<char> Alphabet = SearchValues.Create("abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789.-");

    /// <summary>Allowed package publisher characters.</summary>
    private static readonly SearchValues<char> Publishers = SearchValues.Create("abcdefghijklmnopqrstuvwxyz0123456789");

    /// <summary>Validates a persisted launcher target, including the complete package identity.</summary>
    /// <param name="path">The candidate target.</param>
    /// <returns>Whether the target is a packaged application in AppsFolder.</returns>
    internal static bool IsTarget(string path) =>
        path.StartsWith(Prefix, StringComparison.Ordinal) && IsIdentity(path.AsSpan(Prefix.Length));

    /// <summary>Accepts a package family and application name with no additional path or command syntax.</summary>
    /// <param name="value">The parent-relative parsing name.</param>
    /// <returns>Whether the identifier has the packaged application form.</returns>
    internal static bool IsIdentity(ReadOnlySpan<char> value)
    {
        const int Maximum = 130;
        const int PublisherSize = 13;
        var separator = value.IndexOf('!');
        var publisher = separator - PublisherSize;
        return value.Length <= Maximum && publisher > 1 && separator < value.Length - 1
            && value[publisher - 1] == '_' && !value[..(publisher - 1)].ContainsAnyExcept(Alphabet)
            && !value[publisher..separator].ContainsAnyExcept(Publishers)
            && !value[(separator + 1)..].ContainsAnyExcept(Alphabet);
    }

    /// <summary>Enumerates display names and validated package targets on the calling worker.</summary>
    /// <param name="add">Collects a display name and target.</param>
    /// <param name="token">Cancels between shell calls.</param>
    /// <param name="limit">Maximum entries to inspect, including conventional desktop applications.</param>
    internal static void Read(Action<string, string> add, CancellationToken token, int limit = ItemLimit)
    {
        token.ThrowIfCancellationRequested();
        using var apartment = new ShellApartment();
        var folder = new Guid("1e87508d-89c2-42f0-8a7e-645a0f50ca58");
        var iid = new Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe");
        nint apps;
        Marshal.ThrowExceptionForHR(NativeMethods.SHGetKnownFolderItem(&folder, 0, 0, &iid, &apps));
        try
        {
            var enumerator = Bind(apps);
            try
            {
                Enumerate(enumerator, add, Math.Min(limit, ItemLimit), token);
            }
            finally
            {
                _ = Marshal.Release(enumerator);
            }
        }
        finally
        {
            _ = Marshal.Release(apps);
        }
    }

    /// <summary>Calls IShellItem.BindToHandler with BHID_EnumItems.</summary>
    /// <param name="apps">The AppsFolder interface.</param>
    /// <returns>An owned IEnumShellItems pointer.</returns>
    private static nint Bind(nint apps)
    {
        var handler = new Guid("94f60519-2850-4924-aa5a-d15e84868039");
        var iid = new Guid("70629033-e363-4a28-a567-0db78006e6d7");
        var bind = (delegate* unmanaged[Stdcall]<nint, nint, Guid*, Guid*, nint*, int>)(*(nint**)apps)[FirstMethod];
        nint enumerator;
        Marshal.ThrowExceptionForHR(bind(apps, 0, &handler, &iid, &enumerator));
        return enumerator;
    }

    /// <summary>Reads one IShellItem at a time and releases it even if collection is cancelled.</summary>
    /// <param name="enumerator">Native iterator.</param>
    /// <param name="add">Consumes a localized title and target.</param>
    /// <param name="limit">Bound on inspected items.</param>
    /// <param name="token">Cancellation between records.</param>
    private static void Enumerate(nint enumerator, Action<string, string> add, int limit, CancellationToken token)
    {
        const uint ParsingName = 0x80018001;
        var next = (delegate* unmanaged[Stdcall]<nint, uint, nint*, uint*, int>)(*(nint**)enumerator)[FirstMethod];
        for (var index = 0; index < limit; index++)
        {
            token.ThrowIfCancellationRequested();
            nint item;
            uint fetched;
            if (next(enumerator, 1, &item, &fetched) != 0)
            {
                return;
            }

            try
            {
                var identity = Name(item, ParsingName);
                if (IsIdentity(identity))
                {
                    add(Name(item, 0), Prefix + identity);
                }
            }
            finally
            {
                _ = Marshal.Release(item);
            }
        }
    }

    /// <summary>Copies and releases the result of IShellItem.GetDisplayName.</summary>
    /// <param name="item">Borrowed application item.</param>
    /// <param name="format">Requested SIGDN format.</param>
    /// <returns>Text or an empty name for items without the specified format.</returns>
    private static string Name(nint item, uint format)
    {
        const int GetDisplayName = 5;
        var read = (delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)(*(nint**)item)[GetDisplayName];
        nint text = 0;
        _ = read(item, format, &text);
        try
        {
            return MemoryMarshal.CreateReadOnlySpanFromNullTerminated((char*)text).ToString();
        }
        finally
        {
            Marshal.FreeCoTaskMem(text);
        }
    }
}
