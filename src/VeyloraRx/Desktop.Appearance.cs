// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Core;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx;

/// <summary>Projects theme search into native owner-drawn buttons when the display has space.</summary>
internal sealed partial class Desktop
{
    /// <summary>First of the contiguous appearance command identifiers.</summary>
    private const int FirstStyle = 210;

    /// <summary>End of the appearance commands.</summary>
    private const int StyleEnd = FirstStyle + Appearance.Featured + Appearance.Classic;

    /// <summary>True while the theme grid is on screen.</summary>
    private bool _gallery;

    /// <summary>Gets whether the current query and monitor can show the full gallery.</summary>
    private bool ShowGallery => _grid.Detail.Right > 0 && State.Page == ShellPage.Search && State.Query.AsSpan().Trim().SequenceEqual("#");

    /// <summary>Activates the gallery only for an unfiltered theme query.</summary>
    private void ArrangeGallery()
    {
        var visible = ShowGallery;
        if (!visible && !_gallery)
        {
            return;
        }

        const int FilterRoom = 184;
        _gallery = visible;
        var input = _grid.Input;
        MoveControl(Edit, visible ? input with { Right = input.Right - Px(FilterRoom) } : input);
        _ = ShowWindow(ListWindow, visible ? Hide : ShowWithoutActivation);
        MoveControl(GetDlgItem(Panel, ActionButton), visible ? default : _grid.Action);
        for (var id = FirstStyle; id < StyleEnd; id++)
        {
            var index = id - FirstStyle;
            var button = GetDlgItem(Panel, id);
            if (button == 0)
            {
                button = Child(Panel, id, Appearance.Choices[index].Choice.Title);
            }

            MoveControl(button, visible ? _grid.StyleButton(index, _palette) : default);
            _ = InvalidateRect(button, 0, 0);
        }

        _ = InvalidateRect(Panel, 0, 0);
    }

    /// <summary>Shows both the active preset and keyboard selection on the theme grid.</summary>
    /// <param name="parent">Owner of the control.</param>
    /// <param name="request">Native paint request.</param>
    private void DrawControl(nint parent, in DrawRequest request)
    {
        if (request.Id is >= FirstStyle and < StyleEnd)
        {
            var index = (int)request.Id - FirstStyle;
            var theme = Appearance.Choices[index];
            _palette.StyleButton(request, theme, theme.Choice.Target == _model.Settings.Theme, index == State.SelectedIndex);
            return;
        }

        PaintItem(parent, request);
    }

    /// <summary>Applies a gallery choice through the normal settings conflict and validation path.</summary>
    /// <param name="id">Button identifier.</param>
    private void ChooseStyle(int id)
    {
        if (!_gallery)
        {
            return;
        }

        State.Select(id - FirstStyle);
        InvokeCurrent();
        _ = SetFocus(Edit);
    }

    /// <summary>Handles horizontal traversal and keeps vertical traversal in the same column.</summary>
    /// <param name="key">Virtual key code.</param>
    /// <returns>Whether the gallery handled this key.</returns>
    private bool MoveStyle(int key)
    {
        var distance = key switch
        {
            LeftKey => -1,
            RightKey => 1,
            PreviousKey => -Appearance.Columns,
            NextKey => Appearance.Columns,
            _ => 0,
        };
        if (distance == 0)
        {
            return false;
        }

        State.Move(distance, Appearance.Choices.Length);
        return true;
    }
}
