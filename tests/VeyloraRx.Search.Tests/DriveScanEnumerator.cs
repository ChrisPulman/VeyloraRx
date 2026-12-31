// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Runtime.CompilerServices;

namespace VeyloraRx.Search.Tests;

/// <summary>Provides deterministic directory failure and handle-disposal observations.</summary>
/// <param name="entries">The entries to stream.</param>
/// <param name="error">An optional enumeration failure.</param>
internal sealed class DriveScanEnumerator(DriveScanEntry[] entries, Exception? error = null) : IEnumerator<DriveScanEntry>
{
    /// <summary>The active entry index.</summary>
    private int _position = -1;

    /// <summary>Gets the current metadata entry.</summary>
    public DriveScanEntry Current => entries[_position];

    /// <summary>Gets the current metadata entry through the non-generic interface.</summary>
    object IEnumerator.Current => Current;

    /// <summary>Gets whether the scanner released this directory handle.</summary>
    internal bool Disposed { get; private set; }

    /// <summary>Advances or raises the configured deterministic failure.</summary>
    /// <returns>Whether another entry is available.</returns>
    public bool MoveNext()
    {
        if (error is not null)
        {
            throw error;
        }

        _position++;
        return _position < entries.Length;
    }

    /// <summary>Records that the directory handle was released.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Dispose() => Disposed = true;

    /// <summary>Rejects unsupported enumeration rewinds.</summary>
    /// <exception cref="NotSupportedException">Enumeration cannot be rewound.</exception>
    public void Reset() => throw new NotSupportedException();
}
