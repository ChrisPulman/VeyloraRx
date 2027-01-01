// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Tests;

/// <summary>Checks that menu hints and file-list routing share the assigned keys.</summary>
public sealed class FileGestureBindingsTests
{
    /// <summary>Preserves the established Control shortcuts.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task PreservesFileShortcuts()
    {
        await Assert.That(FileGestureBindings.FromKey('A')).IsEqualTo(FileGesture.Select);
        await Assert.That(FileGestureBindings.FromKey('I')).IsEqualTo(FileGesture.Invert);
        await Assert.That(FileGestureBindings.FromKey('C')).IsEqualTo(FileGesture.Copy);
        await Assert.That(FileGestureBindings.FromKey('X')).IsEqualTo(FileGesture.Cut);
        await Assert.That(FileGestureBindings.FromKey('V')).IsEqualTo(FileGesture.Paste);
    }

    /// <summary>Leaves unassigned keys to their native control.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task LeavesUnassignedKeysUntouched()
    {
        await Assert.That(FileGestureBindings.FromKey(0)).IsEqualTo(FileGesture.None);
        await Assert.That(FileGestureBindings.FromKey('N')).IsEqualTo(FileGesture.None);
        await Assert.That(FileGestureBindings.FromKey('c')).IsEqualTo(FileGesture.None);
    }
}
