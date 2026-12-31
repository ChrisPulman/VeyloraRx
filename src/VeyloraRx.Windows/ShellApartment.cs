// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Windows;

/// <summary>Balances COM references without disturbing an existing single-threaded apartment.</summary>
internal readonly ref struct ShellApartment
{
    /// <summary>Indicates this call acquired an apartment reference.</summary>
    private readonly bool _acquired;

    /// <summary>Initializes a new instance of the <see cref="ShellApartment"/> struct.</summary>
    public ShellApartment() => _acquired = NativeMethods.CoInitializeEx(0, 0) >= 0;

    /// <summary>Releases the reference on the same thread.</summary>
    internal void Dispose()
    {
        if (_acquired)
        {
            NativeMethods.CoUninitialize();
        }
    }
}
