// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Diagnostics;

namespace VeyloraRx.Recovery.Tests;

/// <summary>Test-owned process that waits for a line or EOF on its input pipe after reporting readiness.</summary>
internal static class RecoveryChild
{
    /// <summary>Creates a hidden command interpreter with no startup script or network operation.</summary>
    /// <returns>Launch settings with a private readiness pipe and exit gate.</returns>
    internal static ProcessStartInfo Create() => new(Path.Combine(Environment.SystemDirectory, "cmd.exe"))
    {
        UseShellExecute = false,
        CreateNoWindow = true,
        RedirectStandardInput = true,
        RedirectStandardOutput = true,
        Arguments = "/d /q /c \"echo READY&set /p release=\"",
    };

    /// <summary>Separates cold process startup from the native exit deadline.</summary>
    /// <param name="child">Owned child with an open input pipe.</param>
    /// <returns>Completion when the child has reached its input gate.</returns>
    internal static async Task WaitUntilReady(Process child)
    {
        const int StartupSeconds = 15;
        var line = await child.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(StartupSeconds));
        await Assert.That(line).IsEqualTo("READY");
        await Assert.That(child.HasExited).IsFalse();
    }
}
