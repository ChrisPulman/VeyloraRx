// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Ntfs;

/// <summary>Retains at most one unpacked page while enforcing wire and memory bounds.</summary>
/// <param name="encode">Synchronous encoder for the borrowed page.</param>
[System.Diagnostics.DebuggerDisplay("Packed = {_pages.Count}, Pending = {_names.Count}")]
internal sealed class NtfsPageWriter(Func<IReadOnlyList<string>, byte[]> encode)
{
    /// <summary>Same target size as the desktop drive scanner.</summary>
    private const int PageSize = 2_048;

    /// <summary>Bytes reserved for the page header.</summary>
    private const int Header = 12;

    /// <summary>Full paths awaiting encoding.</summary>
    private readonly List<string> _names = [with(capacity: PageSize)];

    /// <summary>Encoded pages awaiting final journal validation.</summary>
    private readonly List<byte[]> _pages = [];

    /// <summary>Worst-case packed size assuming no shared prefixes.</summary>
    private int _size = Header;

    /// <summary>Gets or sets the remaining generation budget.</summary>
    internal int Remaining { get; set; } = NtfsImage.TotalLimit;

    /// <summary>Queues one verified name, splitting oversized pages before encoding.</summary>
    /// <param name="path">Verified absolute path.</param>
    internal void Add(string path)
    {
        const int Record = 16;
        var bytes = Record + (sizeof(char) * path.Length);
        if (_names.Count == PageSize || bytes > NtfsImage.PageLimit - _size)
        {
            Flush();
        }

        _names.Add(path);
        _size += bytes;
    }

    /// <summary>Completes the final nonempty page.</summary>
    /// <returns>Owned, ordered packed buffers.</returns>
    internal byte[][] Finish()
    {
        if (_names.Count != 0)
        {
            Flush();
        }

        return [.. _pages];
    }

    /// <summary>Charges actual packed bytes against the generation limit.</summary>
    private void Flush()
    {
        var page = encode(_names);
        Remaining = NtfsImage.Reserve(Remaining, page.Length);
        _pages.Add(page);
        _names.Clear();
        _size = Header;
    }
}
