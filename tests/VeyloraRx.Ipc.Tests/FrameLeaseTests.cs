// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Text.Json;

namespace VeyloraRx.Ipc.Tests;

/// <summary>Checks frame ownership across successful, failed and interrupted reads.</summary>
public sealed class FrameLeaseTests
{
    /// <summary>Supplies dirty excess capacity and observes every return.</summary>
    /// <returns>The asynchronous checks.</returns>
    [Test]
    public async Task ReturnsClearedFrame()
    {
        var pool = new FramePool();
        var header = new byte[sizeof(int)];
        var token = CancellationToken.None;
        await using var stream = new MemoryStream();
        var payload = IpcJson.SerializeRequest(new(1, "roundtrip", "status", []));
        await IpcProtocol.WriteFrameAsync(stream, header, payload, token);
        stream.Position = 0;
        var request = await IpcProtocol.ReadFrameAsync(stream, header, IpcJson.ParseRequest, pool, token);
        await Assert.That(request?.RequestId).IsEqualTo("roundtrip");
        await Assert.That(pool.Returns).IsEqualTo(1);
        stream.Position = sizeof(int);
        stream.WriteByte(0);
        stream.Position = 0;
        await Assert.That(async () => await IpcProtocol.ReadFrameAsync(stream, header, IpcJson.ParseRequest, pool, token)).Throws<JsonException>();
        const int AfterInvalid = 2;
        await Assert.That(pool.Returns).IsEqualTo(AfterInvalid);
        stream.SetLength(stream.Length - 1);
        stream.Position = 0;
        await Assert.That(async () => await IpcProtocol.ReadFrameAsync(stream, header, IpcJson.ParseRequest, pool, token)).Throws<EndOfStreamException>();
        await Assert.That(pool.Returns).IsEqualTo(AfterInvalid + 1);
        using var cancellation = new CancellationTokenSource();
        pool.OnRent = cancellation.Cancel;
        stream.Position = 0;
        await Assert.That(async () => await IpcProtocol.ReadFrameAsync(stream, header, IpcJson.ParseRequest, pool, cancellation.Token)).Throws<OperationCanceledException>();
        const int AfterCancellation = 4;
        await Assert.That(pool.Returns).IsEqualTo(AfterCancellation);
        await Assert.That(pool.Cleared).IsTrue();
    }

    /// <summary>Tracks the accessible bytes and an out-of-frame sentinel.</summary>
    private sealed class FramePool : ArrayPool<byte>
    {
        /// <summary>Gets or sets an action triggered after header validation.</summary>
        internal Action? OnRent { get; set; }

        /// <summary>Gets the number of cleanups.</summary>
        internal int Returns { get; private set; }

        /// <summary>Gets whether every return cleared precisely the requested range.</summary>
        internal bool Cleared { get; private set; } = true;

        /// <inheritdoc/>
        public override byte[] Rent(int minimumLength)
        {
            var bytes = new byte[minimumLength + 1];
            bytes.AsSpan().Fill(byte.MaxValue);
            OnRent?.Invoke();
            return bytes;
        }

        /// <inheritdoc/>
        public override void Return(byte[] array, bool clearArray = false)
        {
            Cleared &= !array.AsSpan(0, array.Length - 1).ContainsAnyExcept((byte)0) && array[^1] == byte.MaxValue;
            Returns++;
        }
    }
}
