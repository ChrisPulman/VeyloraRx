// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Settings;

namespace VeyloraRx;

/// <summary>Small allocation-free entrance trajectories, expressed in logical pixels.</summary>
/// <param name="Duration">Duration in milliseconds.</param>
/// <param name="Horizontal">Initial horizontal offset in DIPs.</param>
/// <param name="Vertical">Initial vertical offset in DIPs.</param>
internal readonly record struct PanelMotion(int Duration, int Horizontal, int Vertical)
{
    /// <summary>Chooses a distinct entrance for each desktop family.</summary>
    /// <param name="family">Selected style.</param>
    /// <returns>The opening trajectory.</returns>
    internal static PanelMotion For(ThemeFamily family)
    {
        const int Rise = 14;
        const int Float = 24;
        const int Slide = -12;
        const int Drift = 8;
        const int Lift = 10;
        const int Fluent = 160;
        const int Glass = 220;
        const int Breeze = 120;
        const int Original = 180;
        return family switch
        {
            ThemeFamily.Windows => new(Fluent, 0, Rise),
            ThemeFamily.Mac => new(Glass, 0, Float),
            ThemeFamily.Plasma => new(Breeze, Slide, 0),
            _ => new(Original, Drift, Lift),
        };
    }

    /// <summary>Decays an entrance offset smoothly to its exact final position.</summary>
    /// <param name="elapsed">Elapsed milliseconds.</param>
    /// <returns>Remaining fraction of the initial displacement.</returns>
    internal double Remaining(long elapsed)
    {
        var remaining = 1 - Math.Clamp((double)elapsed / Duration, 0, 1);
        return remaining * remaining * remaining;
    }
}
