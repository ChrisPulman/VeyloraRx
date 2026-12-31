// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace VeyloraRx.Windows.Tests;

/// <summary>Checks cached synchronization property decoding and COM lifetime.</summary>
public sealed class ShellSyncTests
{
    /// <summary>Simulates a failed GetValue call.</summary>
    private const int FailedMode = 2;

    /// <summary>Checks successful values, absent properties, native errors, and release.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task DecodesAndReleasesStores()
    {
        await Assert.That(ShellSync.CompleteRead(0, 0)).IsEqualTo((0U, 0U));
        await Assert.That(Probe(0, 0)).IsEqualTo((0x1234U, 0x5678U, 1));
        await Assert.That(Probe(0, 1)).IsEqualTo((0U, 0U, 1));
        await Assert.That(Probe(0, FailedMode)).IsEqualTo((0U, 0U, 1));
        await Assert.That(Probe(-1, 0)).IsEqualTo((0U, 0U, 1));
    }

    /// <summary>Uses only the existing local test assembly and a missing path.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ReadsLocalMetadataWithoutCloudFiles()
    {
        var path = Environment.ProcessPath!;
        var first = ShellSync.Read(path);
        await Assert.That(first.Transfer).IsEqualTo(0U);
        await Assert.That(ShellSync.Read(path)).IsEqualTo(first);
        var missing = Path.Combine(Path.GetDirectoryName(path)!, $"VeyloraRx-sync-missing-{Guid.NewGuid():N}.txt");
        await Assert.That(ShellSync.Read(missing)).IsEqualTo((0U, 0U));
        await Assert.That(ShellSync.Read(string.Empty)).IsEqualTo((0U, 0U));
        await Assert.That(ShellSync.Read(null!)).IsEqualTo((0U, 0U));
    }

    /// <summary>Creates a stack-owned IPropertyStore vtable with deterministic properties.</summary>
    /// <param name="status">Acquisition status.</param>
    /// <param name="mode">Property response mode.</param>
    /// <returns>Flags and release count.</returns>
    private static unsafe (uint Transfer, uint Placeholder, int Released) Probe(int status, int mode)
    {
        var table = stackalloc nint[6];
        table[2] = (nint)(delegate* unmanaged[Stdcall]<nint, uint>)&Release;
        table[5] = (nint)(delegate* unmanaged[Stdcall]<nint, byte*, byte*, int>)&GetValue;
        var store = stackalloc nint[3];
        store[0] = (nint)table;
        store[1] = mode;
        store[2] = 0;
        var result = ShellSync.CompleteRead(status, (nint)store);
        return (result.Transfer, result.Placeholder, (int)store[2]);
    }

    /// <summary>Records the final release.</summary>
    /// <param name="store">The fake store.</param>
    /// <returns>The remaining reference count.</returns>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static unsafe uint Release(nint store)
    {
        ((nint*)store)[2]++;
        return 0;
    }

    /// <summary>Supplies native unsigned, absent, or failed property values.</summary>
    /// <param name="store">The fake store.</param>
    /// <param name="key">Requested property.</param>
    /// <param name="value">Returned variant.</param>
    /// <returns>The HRESULT.</returns>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static unsafe int GetValue(nint store, byte* key, byte* value)
    {
        const int valueOffset = 8;
        const uint transferId = 103;
        const ushort unsignedType = 19;
        var mode = ((nint*)store)[1];
        *(ushort*)value = mode == 1 ? (ushort)0 : unsignedType;
        *(uint*)(value + valueOffset) = *(uint*)(key + sizeof(Guid)) == transferId ? 0x1234U : 0x5678U;
        return mode == FailedMode ? -1 : 0;
    }
}
