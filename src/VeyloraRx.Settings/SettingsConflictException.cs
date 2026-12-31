// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace VeyloraRx.Settings;

/// <summary>Settings cannot be saved without explicitly replacing an external revision.</summary>
public sealed class SettingsConflictException : InvalidOperationException
{
    /// <summary>Initializes a new instance of the <see cref="SettingsConflictException"/> class.</summary>
    public SettingsConflictException()
        : base("settings: external edits or recovery require reload or explicit overwrite.")
    {
    }

    /// <summary>Initializes a new instance of the <see cref="SettingsConflictException"/> class.</summary>
    /// <param name="message">The error message.</param>
    public SettingsConflictException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="SettingsConflictException"/> class.</summary>
    /// <param name="message">The error message.</param>
    /// <param name="innerException">The underlying cause.</param>
    public SettingsConflictException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
