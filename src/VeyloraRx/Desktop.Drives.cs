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

    /// <summary>Invalidates location identities when a drive letter might be reassigned.</summary>
    private long _deviceGeneration;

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

        if (!DriveWorker.IsCompleted)
        {
            ResetDriveSearch(Drives!);
        }

        _deviceGeneration++;
        RefreshLocations();
        _driveChanges.OnNext(true);
    }

    /// <summary>Coalesces bursts of file changes onto one window message.</summary>
    internal void DrivesChanged()
    {
        if (Interlocked.Exchange(ref _drivePosted, 1) == 0)
        {
            Enqueue(PublishDrives);
        }
    }

    /// <summary>Switches cache policy only after the setting has been accepted.</summary>
    private void ApplyCachePreference()
    {
        if (Drives is not { } catalog || catalog.Persistent == _model.Settings.PersistDriveCache)
        {
            return;
        }

        catalog.Persistent = _model.Settings.PersistDriveCache;
        if (!DriveWorker.IsCompleted)
        {
            ResetDriveSearch(catalog);
        }
    }

    /// <summary>Starts a repair even before the first drive query.</summary>
    private void RebuildDriveCache()
    {
        if (Drives is null)
        {
            _model.AddAlert("Drive search is unavailable in this session.");
            Open(ShellPage.Notifications);
            return;
        }

        ResetDriveSearch(Drives);
        StartDrives();
        Open(ShellPage.Search);
        SetText("/");
    }

    /// <summary>Withdraws the old generation before queuing a single fresh scan.</summary>
    /// <param name="catalog">Shared drive inventory.</param>
    private void ResetDriveSearch(DriveCatalog catalog)
    {
        catalog.Invalidate();
        _model.DriveStatus = catalog.Status;
        if (_requested.Files)
        {
            _matches = [];
            _ = Interlocked.Increment(ref _queryGeneration);
        }

        DrivesChanged();
    }

    /// <summary>Starts discovery once, on first use of the file search prefix.</summary>
    private void StartDrives()
    {
        if (Drives is null || !DriveWorker.IsCompleted)
        {
            return;
        }

        Drives.Persistent = _model.Settings.PersistDriveCache;
        var token = _lifetime.Token;
        _model.DriveStatus = Drives.Status;
        Drives.Request();
        DriveWorker = Task.Run(() => Drives.RunAsync(DrivesChanged, token), token);
        if (RankingWorker.IsCompleted)
        {
            RankingWorker = Task.Run(() => RankAsync(token), token);
        }
    }

    /// <summary>Manual repair never starts an unused index.</summary>
    private void RequestDrives()
    {
        if (!DriveWorker.IsCompleted)
        {
            Drives!.Repair();
        }
    }

    /// <summary>Refreshes the compact projection when its source changes.</summary>
    /// <param name="deviceChanged">Whether the set of connected drives changed.</param>
    private void RefreshCompactIndex(bool deviceChanged)
    {
        if (deviceChanged)
        {
            _folderRevision = _feed!.SupersedeAndReload();
        }
        else if (_driveFilter)
        {
            _feed!.Invalidate();
        }
    }

    /// <summary>Requests another batch without clearing the current selection or blocking the window thread.</summary>
    private void MoreFileResults()
    {
        _fileBudget = _model.VisibleFiles + ShellModel.FileBatch;
        var generation = Interlocked.Increment(ref _queryGeneration);
        _ = _queries.Writer.TryWrite((_requested.Query, true, _fileBudget + 1, generation));
    }

    /// <summary>Reissues only the current file query. No worker reads window state.</summary>
    private void PublishDrives()
    {
        Volatile.Write(ref _drivePosted, 0);
        var previous = _model.DriveStatus;
        _model.DriveStatus = Drives!.Status;
        if (State.Page == ShellPage.Settings && previous != _model.DriveStatus)
        {
            Refresh();
        }

        _driveChanges.OnNext(false);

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
        _ = _queries.Writer.TryWrite((_requested.Query, true, _fileBudget + 1, generation));
    }
}
