// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace VeyloraRx.Settings;

/// <summary>The startup settings and recovery status.</summary>
/// <param name="Settings">The detached validated snapshot.</param>
/// <param name="Recovery">The recovery source, if any.</param>
/// <param name="Error">The primary load failure, if any.</param>
[System.Diagnostics.DebuggerDisplay("Recovery: {Recovery}")]
public sealed record SettingsStartupResult(UserSettings Settings, SettingsRecovery Recovery, Exception? Error);
