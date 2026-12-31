// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace VeyloraRx.Plans;

/// <summary>The calendar interval advanced when an occurrence is completed.</summary>
public enum PlanRecurrence
{
    /// <summary>A single occurrence.</summary>
    None = 0,
    /// <summary>Every calendar day.</summary>
    Daily = 1,
    /// <summary>Every seven calendar days.</summary>
    Weekly = 2,
    /// <summary>Every calendar month, clamping to its last day.</summary>
    Monthly = 3,
}
