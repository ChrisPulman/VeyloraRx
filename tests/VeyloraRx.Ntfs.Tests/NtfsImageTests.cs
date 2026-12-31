// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Diagnostics;
using System.Security.Principal;
using VeyloraRx.Ntfs;

namespace VeyloraRx.Ntfs.Tests;

/// <summary>Checks bounded delivery through the authenticated two-pipe exchange.</summary>
public sealed class NtfsImageTests
{
    /// <summary>Round-trips packed buffers under the requesting token or declines without exposing any data.</summary>
    /// <param name="allow">Whether the builder authorizes this generation.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task TransfersAuthorizedGeneration(bool allow)
    {
        const int Seconds = 10;
        const int Budget = 128 * 1024;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(Seconds));
        using var process = Process.GetCurrentProcess();
        var endpoint = Guid.NewGuid();
        var last = new byte[Budget - 1];
        last[^1] = byte.MaxValue;
        var original = new NtfsImage(1, (long.MaxValue, 1), [[1], last]);
        var server = NtfsSession.OfferPagesAsync(
            endpoint,
            (user, drive, _) =>
            {
                using var thread = WindowsIdentity.GetCurrent(true);
                return allow && drive == 'C' && thread?.User is { } sid && user.Equals(sid) ? original : null;
            },
            timeout.Token);
        var image = await NtfsClient.FetchAsync(endpoint, 'C', Budget, (uint)process.SessionId, () => (uint)process.Id, timeout.Token);
        await Assert.That(await server).IsEqualTo(allow);
        if (!allow)
        {
            await Assert.That(image).IsNull();
            return;
        }

        await Assert.That(image!.Serial).IsEqualTo(original.Serial);
        await Assert.That(image.Cursor).IsEqualTo(original.Cursor);
        await Assert.That(image.Pages[0][0]).IsEqualTo((byte)1);
        await Assert.That(image.Pages[1].AsSpan().SequenceEqual(last)).IsTrue();
    }

    /// <summary>Every prefix is incomplete, including loss immediately before the final byte.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task InterruptionsDiscardEverything()
    {
        await Assert.That(static async () => await NtfsClient.FetchAsync(':', 1, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static async () => await NtfsClient.FetchAsync('C', 1, new(true))).Throws<OperationCanceledException>();
        await using var source = new MemoryStream();
        var original = new NtfsImage(1, (1, 1), [[1], [1]]);
        await original.WriteAsync(source, CancellationToken.None);
        var data = source.ToArray();
        for (var length = 0; length < data.Length; length++)
        {
            await using var broken = new MemoryStream(data, 0, length, false);
            await Assert.That(async () => await NtfsImage.ReadAsync(broken, data.Length, CancellationToken.None)).Throws<EndOfStreamException>();
        }

        source.Position = 0;
        await Assert.That(async () => await NtfsImage.ReadAsync(source, 1, CancellationToken.None)).Throws<InvalidDataException>();
        source.Position = 0;
        await Assert.That(async () => await NtfsImage.ReadAsync(source, data.Length, new(true))).Throws<OperationCanceledException>();
    }

    /// <summary>Rejects corrupt or excessive header fields before allocating their declared buffers.</summary>
    /// <param name="offset">Field byte offset.</param>
    /// <param name="value">Invalid field value.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(0, 0)]
    [Arguments(4, 0)]
    [Arguments(20, -1)]
    [Arguments(24, -1)]
    [Arguments(24, 4097)]
    [Arguments(28, 0)]
    [Arguments(28, int.MaxValue)]
    [Arguments(33, 0)]
    public async Task RejectsMalformedHeader(int offset, int value)
    {
        await using var source = new MemoryStream();
        await new NtfsImage(1, (1, 1), [[1]]).WriteAsync(source, CancellationToken.None);
        BinaryPrimitives.WriteInt32LittleEndian(source.GetBuffer().AsSpan(offset), value);
        source.Position = 0;
        await Assert.That(async () => await NtfsImage.ReadAsync(source, int.MaxValue, CancellationToken.None)).Throws<InvalidDataException>();
    }
}
