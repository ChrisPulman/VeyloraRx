// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace VeyloraRx.Settings;

/// <summary>The source of a startup recovery snapshot.</summary>
public enum SettingsRecovery
{
    /// <summary>The primary settings loaded normally.</summary>
    None = 0,
    /// <summary>A validated backup was used.</summary>
    Backup = 1,
    /// <summary>Safe compiled defaults were used.</summary>
    Defaults = 2,
}
