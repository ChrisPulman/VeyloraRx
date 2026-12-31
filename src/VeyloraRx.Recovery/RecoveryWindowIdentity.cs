// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace VeyloraRx.Recovery;

/// <summary>Identifies one originally visible Explorer taskbar without executable journal instructions.</summary>
/// <param name="Handle">The borrowed taskbar handle.</param>
/// <param name="Explorer">The exact Explorer process lifetime.</param>
/// <param name="Secondary">Whether this is a secondary taskbar.</param>
[System.Diagnostics.DebuggerDisplay("RecoveryWindowIdentity: {ToString(),nq}")]
public readonly record struct RecoveryWindowIdentity(long Handle, RecoveryOwner Explorer, bool Secondary);
