// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Windows;

/// <summary>Defines equal workspace arrangements.</summary>
public enum WindowLayoutKind
{
    /// <summary>Places windows side by side.</summary>
    Columns = 0,
    /// <summary>Places windows one above another.</summary>
    Rows = 1,
    /// <summary>Uses balanced rows with equal-width cells within each row.</summary>
    Grid = 2,
}
