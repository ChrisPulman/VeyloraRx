// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Text;

namespace VeyloraRx.Ipc;

/// <summary>Bounded wire framing and explicit AOT-safe serialization.</summary>
public static class IpcProtocol
{
    /// <summary>Encoded frame byte limit.</summary>
    private const int FrameLimit = 65_536;

    /// <summary>Gets the maximum encoded frame length.</summary>
    public static int MaximumFrameLength => FrameLimit;

    /// <summary>Serializes a response using the closed protocol schema.</summary>
    /// <param name="response">The safe response.</param>
    /// <returns>The JSON envelope.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static string FormatResponse(IpcResponse response) => Encoding.UTF8.GetString(IpcJson.SerializeResponse(response).Span);

    /// <summary>Decodes a bounded frame before releasing its temporary storage.</summary>
    /// <typeparam name="T">Owned result of the synchronous decoder.</typeparam>
    /// <param name="stream">Connected transport.</param>
    /// <param name="header">Four bytes shared by sequential reads and writes of this exchange.</param>
    /// <param name="decode">Consumes only the declared bytes and must not retain the memory.</param>
    /// <param name="cancellationToken">Exchange deadline.</param>
    /// <returns>The decoded message.</returns>
    /// <exception cref="InvalidDataException">The declared length is outside the protocol limits.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ValueTask<T> ReadFrameAsync<T>(Stream stream, byte[] header, Func<ReadOnlyMemory<byte>, T> decode, CancellationToken cancellationToken) =>
        ReadFrameAsync(stream, header, decode, ArrayPool<byte>.Shared, cancellationToken);

    /// <summary>Reads a message using the supplied payload pool.</summary>
    /// <typeparam name="T">Decoded message type.</typeparam>
    /// <param name="stream">Connected transport.</param>
    /// <param name="header">Exchange header storage.</param>
    /// <param name="decode">Synchronous decoder with a scoped borrowing contract.</param>
    /// <param name="pool">Source of temporary frame storage.</param>
    /// <param name="cancellationToken">Exchange deadline.</param>
    /// <returns>The owned message.</returns>
    /// <exception cref="InvalidDataException">The frame length is invalid.</exception>
    internal static async ValueTask<T> ReadFrameAsync<T>(Stream stream, byte[] header, Func<ReadOnlyMemory<byte>, T> decode, ArrayPool<byte> pool, CancellationToken cancellationToken)
    {
        await stream.ReadExactlyAsync(header.AsMemory(0, sizeof(int)), cancellationToken).ConfigureAwait(false);
        var length = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (length <= 0 || length > MaximumFrameLength)
        {
            throw new InvalidDataException("Invalid frame length.");
        }

        var payload = pool.Rent(length);
        try
        {
            var frame = payload.AsMemory(0, length);
            await stream.ReadExactlyAsync(frame, cancellationToken).ConfigureAwait(false);
            return decode(frame);
        }
        finally
        {
            payload.AsSpan(0, length).Clear();
            pool.Return(payload);
        }
    }

    /// <summary>Performs the bounded protocol operation.</summary>
    /// <param name="stream">The stream.</param>
    /// <param name="header">The exchange header buffer.</param>
    /// <param name="payload">The payload.</param>
    /// <param name="cancellationToken">The cancellationToken.</param>
    /// <returns>The operation result.</returns>
    /// <exception cref="ArgumentNullException">The operation failed with ArgumentNullException.</exception>
    /// <exception cref="InvalidOperationException">The operation failed with InvalidOperationException.</exception>
    /// <exception cref="InvalidDataException">The operation failed with InvalidDataException.</exception>
    internal static async ValueTask WriteFrameAsync(Stream stream, byte[] header, ReadOnlyMemory<byte> payload, CancellationToken cancellationToken)
    {
        if (payload.IsEmpty || payload.Length > MaximumFrameLength)
        {
            throw new InvalidDataException("Invalid frame length.");
        }

        BinaryPrimitives.WriteInt32LittleEndian(header, payload.Length);
        await stream.WriteAsync(header.AsMemory(0, sizeof(int)), cancellationToken).ConfigureAwait(false);
        await stream.WriteAsync(payload, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }
}
