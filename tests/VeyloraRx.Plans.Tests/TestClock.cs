// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace VeyloraRx.Plans.Tests;

/// <summary>A deterministic test clock.</summary>
internal sealed class TestClock : TimeProvider
{
    /// <summary>The current instant.</summary>
    private DateTimeOffset _now = DateTimeOffset.UnixEpoch;

    /// <inheritdoc/>
    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

    /// <inheritdoc/>
    public override DateTimeOffset GetUtcNow() => _now;

    /// <summary>Advances test time.</summary>
    /// <param name="duration">The elapsed duration.</param>
    internal void Advance(TimeSpan duration) => _now += duration;
}
