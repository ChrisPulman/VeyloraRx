// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace VeyloraRx.Plans;

/// <summary>Identifies a productivity item.</summary>
public enum PlanKind
{
    /// <summary>A task.</summary>
    Todo = 0,
    /// <summary>A scheduled appointment.</summary>
    Appointment = 1,
    /// <summary>A countdown.</summary>
    Timer = 2,
}
