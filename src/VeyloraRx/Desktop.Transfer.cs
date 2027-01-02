// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Core;
using VeyloraRx.Windows;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx;

/// <summary>Projects a single worker's counters onto the desktop thread.</summary>
internal sealed partial class Desktop
{
    /// <summary>Meter for the currently displayed transfer only.</summary>
    private TransferMeter? _meter;

    /// <summary>Number of selected roots, independent of any nested files.</summary>
    private int _transferTotal;

    /// <summary>Activity description without any file names.</summary>
    private string _activity = string.Empty;

    /// <summary>Gets the status shared by every open file browser.</summary>
    internal string? TransferLabel { get; private set; }

    /// <summary>Gets the hint for the compact folder search field.</summary>
    private string FileCue => _fileMode.Length == 0 ? TransferLabel ?? _files.Cue : _files.Cue;

    /// <summary>Shows progress before starting the worker without pre-scanning folders.</summary>
    /// <param name="command">File action.</param>
    /// <param name="total">Selected roots.</param>
    /// <param name="token">Transfer lifetime.</param>
    /// <returns>The worker's own counters.</returns>
    private TransferMeter BeginProgress(string command, int total, CancellationToken token)
    {
        if (command is not ("copy" or "move" or ZipAction or NewBitmapAction))
        {
            return new(token);
        }

        _activity = command switch
        {
            ZipAction => "Compressing",
            NewBitmapAction => "Creating bitmap",
            "move" => "Moving",
            _ => "Copying",
        };
        _transferTotal = total;
        _meter = new(token, Bar) { StagingName = command is "copy" or ZipAction or NewBitmapAction ? ExplorerFiles.NewStagingName() : null };
        UpdateProgress();
        return _meter;
    }

    /// <summary>Handles both the compact action and the standalone button.</summary>
    private void CancelTransfer()
    {
        _operation?.Cancel();
        UpdateProgress();
    }

    /// <summary>Ignores wakeups from a retired transfer and formats one shared label per update.</summary>
    private void UpdateProgress()
    {
        if (_meter is null)
        {
            return;
        }

        var (completed, bytes) = _meter.Read();
        if (_meter.Token.IsCancellationRequested)
        {
            TransferLabel = "Cancelling file operation…";
        }
        else
        {
            TransferLabel = bytes == 0
                ? $"{_activity}   ·   {completed:N0} of {_transferTotal:N0} items"
                : $"{_activity}   ·   {completed:N0} of {_transferTotal:N0} items   ·   {bytes:N0} bytes";
        }

        _transferProgress.OnNext(TransferLabel);

        UpdateFileCue();
    }

    /// <summary>Clears the shared status before publishing final results.</summary>
    private void EndProgress()
    {
        _meter = null;
        TransferLabel = null;
        UpdateFileCue();
    }

    /// <summary>Leaves active filters and filename prompts intact.</summary>
    private void UpdateFileCue()
    {
        if (State.Page == ShellPage.Files)
        {
            _ = SendText(Edit, 0x1501, 1, FileCue);
        }
    }
}
