// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx;

/// <summary>Computes shared device-pixel edges for each control and the surrounding artwork.</summary>
[System.Diagnostics.DebuggerDisplay("{Width} × {Height}")]
internal readonly partial record struct PanelGrid
{
    /// <summary>Initializes a new instance of the <see cref="PanelGrid"/> struct.</summary>
    /// <param name="width">Client width.</param>
    /// <param name="height">Client height.</param>
    /// <param name="colors">DPI context.</param>
    /// <param name="metrics">Layout dimensions.</param>
    internal PanelGrid(int width, int height, Palette colors, ViewMetrics metrics)
    {
        const int MinSideWidth = 670;
        const int MinHeight = 460;
        const int Card = 282;
        const int Inset = 20;
        const int StartRows = 150;
        const int EndRows = 56;
        const int SearchTop = 58;
        const int SearchBottom = 108;
        const int IconInset = 44;
        const int EditOffset = 13;
        const int EditHeight = 26;
        const int CloseWidth = 36;
        const int ChipWidth = 126;
        const int HeaderTop = 10;
        const int HeaderBottom = 46;
        const int ActionHeight = 42;
        const int CardTop = 128;
        const int CardGap = 16;
        Width = width;
        Height = height;
        int Px(int size) => colors.Scale(size);
        var margin = Px(Inset);
        var right = width - margin;
        var wide = width >= Px(MinSideWidth) && height >= Px(MinHeight);
        var split = wide ? right - Px(Card) : right;
        var bottom = height - Px(EndRows);
        var top = Px(StartRows);
        var row = Px(metrics.Row);
        var wholeRows = Math.Max(1, (bottom - top) / row);
        PageRows = wholeRows;
        Search = Box(margin, Px(SearchTop), right, Px(SearchBottom));
        Input = Box(margin + Px(IconInset), Search.Top + Px(EditOffset), right - margin, Search.Top + Px(EditOffset + EditHeight));
        Results = Box(margin, top, wide ? split - Px(CardGap) : split, top + (row * wholeRows));
        Detail = wide ? Box(split, Px(CardTop), right, bottom) : default;
        Action = wide ? Box(split + margin, bottom - Px(ActionHeight) - margin, right - margin, bottom - margin) : default;
        if (wide && colors.Family == Settings.ThemeFamily.Plasma)
        {
            Detail = Box(margin, Detail.Top, margin + Px(Card), bottom);
            Action = Box(Detail.Left + margin, Action.Top, Detail.Right - margin, Action.Bottom);
            Results = Box(Detail.Right + Px(CardGap), top, right, Results.Bottom);
        }

        var arrowWidth = Px(CloseWidth);
        NextPage = Box(Results.Right - arrowWidth, Search.Bottom, Results.Right, Results.Top);
        PreviousPage = Box(NextPage.Left - arrowWidth, Search.Bottom, NextPage.Left, Results.Top);
        Close = Box(right - Px(CloseWidth), Px(HeaderTop), right, Px(HeaderBottom));
        Desktops = Box(Close.Left - Px(ChipWidth), Close.Top, Close.Left, Close.Bottom);
        Explorer = wide ? Box(Desktops.Left - Px(ChipWidth + ChipWidth), Close.Top, Desktops.Left - Px(ChipWidth), Close.Bottom) : default;
        Layout = wide ? Box(Desktops.Left - Px(ChipWidth), Close.Top, Desktops.Left, Close.Bottom) : default;
    }

    /// <summary>Gets the width.</summary>
    internal int Width { get; }

    /// <summary>Gets the height.</summary>
    internal int Height { get; }

    /// <summary>Gets the search.</summary>
    internal NativeRect Search { get; }

    /// <summary>Gets the input.</summary>
    internal NativeRect Input { get; }

    /// <summary>Gets the results.</summary>
    internal NativeRect Results { get; }

    /// <summary>Gets the number of whole rows at this size and DPI.</summary>
    internal int PageRows { get; }

    /// <summary>Gets the preceding page button bounds.</summary>
    internal NativeRect PreviousPage { get; }

    /// <summary>Gets the following page button bounds.</summary>
    internal NativeRect NextPage { get; }

    /// <summary>Gets the detail.</summary>
    internal NativeRect Detail { get; }

    /// <summary>Gets the action.</summary>
    internal NativeRect Action { get; }

    /// <summary>Gets the desktops.</summary>
    internal NativeRect Desktops { get; }

    /// <summary>Gets the direct file window button.</summary>
    internal NativeRect Explorer { get; }

    /// <summary>Gets the layout.</summary>
    internal NativeRect Layout { get; }

    /// <summary>Gets the close.</summary>
    internal NativeRect Close { get; }

    /// <summary>Computes a non-inverted device rectangle.</summary>
    /// <param name="left">The left.</param>
    /// <param name="top">The top.</param>
    /// <param name="right">The right.</param>
    /// <param name="bottom">The bottom.</param>
    /// <returns>The resulting box value.</returns>
    internal static NativeRect Box(int left, int top, int right, int bottom) =>
        new() { Left = left, Top = top, Right = Math.Max(left, right), Bottom = Math.Max(top, bottom) };
}
