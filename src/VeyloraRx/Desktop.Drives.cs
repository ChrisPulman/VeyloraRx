// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Core;

namespace VeyloraRx;

/// <summary>Bridges drive changes to the existing latest-query ranking and window message queues.</summary>
internal sealed partial class Desktop
{
    /// <summary>Whether an inventory notification is already posted.</summary>
    private int _drivePosted;

    /// <summary>Gets the optional drive index.</summary>
    internal DriveCatalog? Drives { get; init; }

    /// <summary>Gets the drive scan and watch lifetime.</summary>
    internal Task DriveWorker { get; private set; } = Task.CompletedTask;

    /// <summary>Handles volume arrival and removal notifications.</summary>
    /// <param name="reason">Device event.</param>
    internal void DeviceChanged(nuint reason)
    {
        const int Arrival = 0x8000;
        const int Removal = 0x8004;
        if (reason is not (Arrival or Removal))
        {
            return;
        }

        RefreshLocations();
        foreach (var explorer in _explorers.Values)
        {
            explorer.RefreshIndex(true);
        }

        RequestDrives();
        _feed?.Invalidate();
    }

    /// <summary>Coalesces bursts of file changes onto one window message.</summary>
    internal void DrivesChanged()
    {
        if (Interlocked.Exchange(ref _drivePosted, 1) == 0)
        {
            Enqueue(PublishDrives);
        }
    }

    /// <summary>Starts discovery once, on first use of the file search prefix.</summary>
    private void StartDrives()
    {
        if (Drives is null || !DriveWorker.IsCompleted)
        {
            return;
        }

        var token = _lifetime.Token;
        _model.DriveStatus = Drives.Status;
        Drives.Request();
        DriveWorker = Task.Run(() => Drives.RunAsync(DrivesChanged, token), token);
        if (RankingWorker.IsCompleted)
        {
            RankingWorker = Task.Run(() => RankAsync(token), token);
        }
    }

    /// <summary>Manual repair and device events never start an unused index.</summary>
    private void RequestDrives()
    {
        if (!DriveWorker.IsCompleted)
        {
            Drives!.Request();
        }
    }

    /// <summary>Reissues only the current file query. No worker reads window state.</summary>
    private void PublishDrives()
    {
        Volatile.Write(ref _drivePosted, 0);
        _model.DriveStatus = Drives!.Status;
        foreach (var explorer in _explorers.Values)
        {
            explorer.RefreshIndex();
        }

        if (_driveFilter)
        {
            _feed!.Invalidate();
        }

        if (!_requested.Files)
        {
            return;
        }

        if (State.Page != ShellPage.Search)
        {
            _requested = (string.Empty, false);
            _matches = [];
            _ = Interlocked.Increment(ref _queryGeneration);
            return;
        }

        var generation = Interlocked.Increment(ref _queryGeneration);
        _ = _queries.Writer.TryWrite((_requested.Query, true, generation));
    }
}
