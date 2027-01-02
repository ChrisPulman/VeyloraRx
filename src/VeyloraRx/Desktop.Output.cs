// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Controls;
using VeyloraRx.Core;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx;

/// <summary>Observes the selected audio device only while the Control centre is visible.</summary>
internal sealed partial class Desktop
{
    /// <summary>Owns the source thread and callback subscription.</summary>
    private OutputMonitor? _output;

    /// <summary>Gets the audio endpoint factory.</summary>
    internal Func<bool, IAudioEndpoint> OpenOutput { get; init; } = AudioEndpoint.Open;

    /// <summary>Gets the default audio identity check.</summary>
    internal Func<string, bool, bool> CurrentOutput { get; init; } = AudioEndpoint.IsCurrent;

    /// <summary>Invalidates stale readings on navigation.</summary>
    /// <param name="page">Selected launcher page.</param>
    private void OutputPage(ShellPage page)
    {
        _model.InputSelected = false;
        _model.Output = default;
        if (page == ShellPage.Controls)
        {
            _output ??= new(OpenOutput, CurrentOutput, Enqueue, DisplayOutput);
            _output.RequestOutput();
        }
        else
        {
            _output?.Hide();
        }
    }

    /// <summary>Issues one explicit action and waits for confirmation before accepting another.</summary>
    /// <param name="target">Selected playback action.</param>
    private void AdjustOutput(string target)
    {
        if (target == OutputReading.Switch)
        {
            _model.InputSelected = !_model.InputSelected;
            _model.Output = default;
            _output!.RequestOutput(input: _model.InputSelected);
            Refresh();
            State.Select(_model.Rows.FindIndex(static row => row.Target == OutputReading.Switch));
            return;
        }

        var reading = _model.Output;
        if (reading.Device is null)
        {
            if (reading.Notice is not null)
            {
                State.Close();
                ExecuteControl("sound");
            }

            return;
        }

        var change = target switch
        {
            OutputReading.Up => AudioChange.Louder,
            OutputReading.Down => AudioChange.Quieter,
            _ => reading.Muted ? AudioChange.Unmute : AudioChange.Mute,
        };
        _output!.RequestOutput(reading.Device, change, _model.InputSelected);
        DisplayOutput(default);
    }

    /// <summary>Updates only the three live rows while preserving the current selection and scroll position.</summary>
    /// <param name="reading">Latest state for this generation.</param>
    private void DisplayOutput(OutputReading reading)
    {
        const uint GetTop = 0x18E;
        const uint SetTop = 0x197;
        const uint DeleteString = 0x182;
        const uint InsertString = 0x181;
        _model.Output = reading;
        var rows = _model.Rows;
        if (rows.Count == 0 || rows[0].Verb != OutputReading.Verb)
        {
            return;
        }

        var top = SendMessage(ListWindow, GetTop, 0, 0);
        _ = SendMessage(ListWindow, SetRedraw, 0, 0);
        for (var index = 0; index < rows.Count && rows[index].Verb == OutputReading.Verb; index++)
        {
            var row = reading.Row(rows[index].Target, _model.InputSelected);
            rows[index] = row;
            _ = SendMessage(ListWindow, DeleteString, (nuint)index, 0);
            _ = SendText(ListWindow, InsertString, (nuint)index, row.Title);
        }

        SelectRow(State.SelectedIndex);
        _ = SendMessage(ListWindow, SetTop, (nuint)top, 0);
        _ = SendMessage(ListWindow, SetRedraw, 1, 0);
        _ = InvalidateRect(ListWindow, 0, 0);
    }
}
