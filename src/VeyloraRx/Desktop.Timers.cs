// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx;

/// <summary>Isolates timer persistence failures from the recovery and desktop message loop.</summary>
internal sealed partial class Desktop
{
    /// <summary>Defers the next persistence attempt after a failed timer update.</summary>
    private long _retryTimersAt;

    /// <summary>Retries a rolled back timer completion without flooding the local disk or alerts.</summary>
    /// <param name="now">Current monotonic milliseconds.</param>
    internal void CheckTimers(long now)
    {
        if (now < _retryTimersAt)
        {
            return;
        }

        try
        {
            _model.Plans.Tick();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            const int Backoff = 30_000;
            _retryTimersAt = now + Backoff;
            _model.AddAlert("Timer changes could not be saved. VeyloraRx will retry in 30 seconds.");
        }
    }
}
