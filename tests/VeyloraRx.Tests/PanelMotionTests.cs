// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Settings;

namespace VeyloraRx.Tests;

/// <summary>Checks bounded theme entrances without requiring a native window.</summary>
public sealed class PanelMotionTests
{
    /// <summary>Each family has a distinct, short trajectory with an exact resting position.</summary>
    /// <returns>Timing and allocation assertions.</returns>
    [Test]
    public async Task EntrancesAreDistinctAndSettle()
    {
        const int Limit = 250;
        const int Half = 2;
        const int Samples = 1024;
        var seen = new HashSet<PanelMotion>();
        foreach (var family in Enum.GetValues<ThemeFamily>())
        {
            var profile = PanelMotion.For(family);
            await Assert.That(seen.Add(profile)).IsTrue();
            var sum = profile.Remaining(0);
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var sample = 0; sample < Samples; sample++)
            {
                sum += profile.Remaining(sample);
            }

            var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            await Assert.That(bytes).IsEqualTo(0L);
            await Assert.That(sum).IsGreaterThan(1D);
            await Assert.That(profile.Duration).IsGreaterThan(0);
            await Assert.That(profile.Duration).IsLessThanOrEqualTo(Limit);
            await Assert.That(profile.Remaining(-1)).IsEqualTo(1D);
            await Assert.That(profile.Remaining(0)).IsEqualTo(1D);
            await Assert.That(profile.Remaining(profile.Duration)).IsEqualTo(0D);
            await Assert.That(profile.Remaining(long.MaxValue)).IsEqualTo(0D);
            await Assert.That(profile.Remaining(profile.Duration / Half)).IsGreaterThan(0D);
            await Assert.That(profile.Remaining(profile.Duration / Half)).IsLessThan(1D);
        }
    }

    /// <summary>Accessibility options override the theme.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task AccessibilityGates()
    {
        const string AutoTheme = "System";
        await Assert.That(Desktop.AllowsMotion("HighContrast", 1, 1, 0)).IsFalse();
        await Assert.That(Desktop.AllowsMotion(AutoTheme, 0, 1, 0)).IsFalse();
        await Assert.That(Desktop.AllowsMotion(AutoTheme, 1, 0, 0)).IsFalse();
        await Assert.That(Desktop.AllowsMotion(AutoTheme, 1, 1, 1)).IsFalse();
        await Assert.That(Desktop.AllowsMotion(AutoTheme, 1, 1, 0)).IsTrue();
    }
}
