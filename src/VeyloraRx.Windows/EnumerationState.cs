// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Windows;

/// <summary>Roots enumeration state across the synchronous callback.</summary>
[System.Diagnostics.DebuggerDisplay("{Items.Count} windows")]
internal sealed class EnumerationState
{
    /// <summary>Initializes a new instance of the <see cref="EnumerationState"/> class.</summary>
    /// <param name="owner">The native adapter.</param>
    /// <param name="items">The result storage.</param>
    /// <param name="excludedWindow">The excluded shell surface.</param>
    internal EnumerationState(NativeWindowSystem owner, List<WindowItem> items, nint excludedWindow = 0)
    {
        Owner = owner;
        Items = items;
        ExcludedWindow = excludedWindow;
    }

    /// <summary>Gets the adapter.</summary>
    internal NativeWindowSystem Owner { get; }

    /// <summary>Gets the current snapshot.</summary>
    internal List<WindowItem> Items { get; }

    /// <summary>Gets the excluded shell surface.</summary>
    internal nint ExcludedWindow { get; }
}
