// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.ComponentModel;
using Microsoft.Win32.SafeHandles;
using VeyloraRx.Ntfs;

namespace VeyloraRx.Ntfs.Tests;

/// <summary>Verifies read-only native request boundaries without requiring elevation.</summary>
public sealed class NtfsVolumeTests
{
    /// <summary>Journal query control.</summary>
    private const uint Query = 0x900F4;

    /// <summary>Native access-denied error.</summary>
    private const int Denied = 5;

    /// <summary>Verifies local path selection and access permissions.</summary>
    /// <param name="privileged">Whether volume access is requested.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task OpensReadOnlyPath(bool privileged)
    {
        string? path = null;
        uint access = 0;
        using var expected = new SafeFileHandle(1, false);
        using var actual = NtfsVolume.Open('c', privileged, (name, flags) =>
        {
            path = name;
            access = flags;
            return (expected, 0);
        });
        await Assert.That(path).IsEqualTo(privileged ? @"\\.\C:" : @"C:\");
        await Assert.That(access).IsEqualTo(privileged ? 0x80000000U : 0U);
        await Assert.That(actual).IsSameReferenceAs(expected);
    }

    /// <summary>Rejects invalid drive names and closes handles returned by failed native opens.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsInvalidOpens()
    {
        using var invalid = new SafeFileHandle(-1, false);
        await Assert.That(() => NtfsVolume.Open('?', false, (_, _) => (invalid, Denied))).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => NtfsVolume.Open('[', false, (_, _) => (invalid, Denied))).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => NtfsVolume.Open('C', false, (_, _) => (invalid, Denied))).Throws<Win32Exception>();
        await Assert.That(invalid.IsClosed).IsTrue();
        var failure = NtfsVolume.NativeOpen("\0", 0);
        using (failure.Handle)
        {
            await Assert.That(failure.Handle.IsInvalid).IsTrue();
        }
    }

    /// <summary>Returns native byte counts, maps EOF and reports other errors.</summary>
    /// <param name="error">Synthetic native error.</param>
    /// <param name="control">Allowed operation.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(0, Query)]
    [Arguments(38, Query)]
    [Arguments(Denied, Query)]
    [Arguments(0, 0x900B3U)]
    [Arguments(0, 0x900BBU)]
    [Arguments(0, 0x903ABU)]
    public async Task RoutesNativeResults(int error, uint control)
    {
        using var handle = new SafeFileHandle(1, false);
        bool Read(SafeFileHandle _, uint request, ReadOnlySpan<byte> input, Span<byte> output, out int written, out int failure)
        {
            input.CopyTo(output);
            written = input.Length;
            failure = error;
            return request == control && error == 0;
        }

        using var volume = new NtfsVolume(handle, Read);
        var data = new byte[1];
        if (error == Denied)
        {
            await Assert.That(() => volume.Read(control, [1], data)).Throws<Win32Exception>();
            return;
        }

        await Assert.That(volume.Read(control, [1], data)).IsEqualTo(error == 0 ? 1 : 0);
        await Assert.That(data[0]).IsEqualTo((byte)1);
        await Assert.That(() => volume.Read(0, [], data)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Rejects reads after the owned handle is released.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsDisposedReads()
    {
        var volume = new NtfsVolume(new SafeFileHandle(1, false), static (SafeFileHandle _, uint _, ReadOnlySpan<byte> _, Span<byte> _, out int _, out int _) => throw new InvalidOperationException());
        volume.Dispose();
        await Assert.That(() => volume.Read(Query, [], [])).Throws<ObjectDisposedException>();
    }

    /// <summary>Queries the native system-volume journal through an unelevated root handle.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ReadsNativeJournal()
    {
        var root = Path.GetPathRoot(Environment.SystemDirectory)!;
        using var volume = new NtfsVolume(root[0], false);
        const int BufferSize = 128;
        var buffer = new byte[BufferSize];
        await Assert.That(volume.Read(Query, [], buffer)).IsGreaterThan(0);
        await Assert.That(() => volume.Read(Query, [], [])).Throws<Win32Exception>();
    }
}
