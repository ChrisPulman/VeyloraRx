// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace VeyloraRx.Recovery;

/// <summary>Identifies one exact process lifetime in an interactive session.</summary>
/// <param name="ProcessId">The process identifier.</param>
/// <param name="CreationTicks">The UTC creation time ticks.</param>
/// <param name="SessionId">The interactive session identifier.</param>
[System.Diagnostics.DebuggerDisplay("RecoveryOwner: {ToString(),nq}")]
public readonly record struct RecoveryOwner(int ProcessId, long CreationTicks, int SessionId);
