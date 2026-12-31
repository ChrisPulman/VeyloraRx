// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx;

/// <summary>Decodes Windows sync transfer flags and file availability without opening contents.</summary>
internal static class SyncState
{
    /// <summary>Offline, recall on open or recall on data access.</summary>
    internal const FileAttributes Remote = FileAttributes.Offline | (FileAttributes)0x40000 | (FileAttributes)0x400000;

    /// <summary>Explicitly retained by the provider.</summary>
    internal const FileAttributes Pinned = (FileAttributes)0x80000;

    /// <summary>Eligible for eviction.</summary>
    internal const FileAttributes Unpinned = (FileAttributes)0x100000;

    /// <summary>Resolves transfer conditions before availability.</summary>
    /// <param name="attributes">Enumeration attributes.</param>
    /// <param name="transfer">System.SyncTransferStatus.</param>
    /// <param name="placeholder">System.FilePlaceholderStatus.</param>
    /// <returns>The most relevant user-facing state.</returns>
    internal static SyncMark Resolve(FileAttributes attributes, uint transfer, uint placeholder)
    {
        const uint Error = 0x10;
        const uint Warning = 0x80;
        const uint Excluded = 0x100;
        const uint Paused = 0x08;
        const uint Transferring = 0x04 | 0x20;
        const uint Pending = 0x01 | 0x02 | 0x200;
        if ((transfer & Error) != 0)
        {
            return SyncMark.Failed;
        }

        if ((transfer & Warning) != 0)
        {
            return SyncMark.Warning;
        }

        if ((transfer & Excluded) != 0)
        {
            return SyncMark.Excluded;
        }

        if ((transfer & Paused) != 0)
        {
            return SyncMark.Paused;
        }

        if ((transfer & Transferring) != 0)
        {
            return SyncMark.Syncing;
        }

        return (transfer & Pending) != 0 ? SyncMark.Pending : Availability(attributes, placeholder);
    }

    /// <summary>Returns the glyph and the corresponding readable label.</summary>
    /// <param name="state">Provider state.</param>
    /// <returns>Fluent symbol and text.</returns>
    internal static (string Glyph, string Label) Describe(SyncMark state) => state switch
    {
        SyncMark.Online => ("\uE753", "Online only"),
        SyncMark.Local => ("\uE930", "Available on this device"),
        SyncMark.Pinned => ("\uEC61", "Always available"),
        SyncMark.Pending => ("\uE823", "Sync pending"),
        SyncMark.Syncing => ("\uE895", "Syncing"),
        SyncMark.Paused => ("\uE769", "Sync paused"),
        SyncMark.Excluded => ("\uE711", "Excluded from sync"),
        SyncMark.Warning => ("\uE7BA", "Sync needs attention"),
        SyncMark.Failed => ("\uEA39", "Sync error"),
        _ => (string.Empty, string.Empty),
    };

    /// <summary>Distinguishes real placeholders from the default Windows property on ordinary files.</summary>
    /// <param name="attributes">File attributes.</param>
    /// <param name="placeholder">Placeholder state flags.</param>
    /// <returns>Availability or an empty cell.</returns>
    private static SyncMark Availability(FileAttributes attributes, uint placeholder)
    {
        const uint Cloud = 8;
        const uint Full = 2;
        const uint Keep = 1;
        if ((attributes & Remote) != 0 || (placeholder & (Cloud | Full)) == Cloud)
        {
            return SyncMark.Online;
        }

        if ((attributes & Pinned) != 0 || (placeholder & (Cloud | Keep)) == (Cloud | Keep))
        {
            return SyncMark.Pinned;
        }

        return (attributes & Unpinned) != 0 || (placeholder & Cloud) != 0 ? SyncMark.Local : SyncMark.None;
    }
}
