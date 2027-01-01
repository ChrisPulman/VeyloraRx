// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Recovery;

/// <summary>Outcome of one complete guard health observation.</summary>
internal enum ProbeResult
{
    /// <summary>The window processed a null message.</summary>
    Responsive = 0,

    /// <summary>The health check failed without an emergency signal.</summary>
    Stalled = 1,

    /// <summary>The host released the guard.</summary>
    Released = 2,

    /// <summary>Recovery must proceed without further health checks.</summary>
    Emergency = 3,
}
