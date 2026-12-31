// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Controls;

/// <summary>Executes a trusted control centre handoff.</summary>
public interface IControlLauncher
{
    /// <summary>Executes a catalogue command.</summary>
    /// <param name="control">The trusted catalogue entry.</param>
    void Execute(SystemControl control);
}
