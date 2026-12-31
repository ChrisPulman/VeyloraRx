// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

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

    /// <summary>Performs the bounded protocol operation.</summary>
    /// <param name="stream">The stream.</param>
    /// <param name="cancellationToken">The cancellationToken.</param>
    /// <returns>The operation result.</returns>
    /// <exception cref="ArgumentNullException">The operation failed with ArgumentNullException.</exception>
    /// <exception cref="InvalidOperationException">The operation failed with InvalidOperationException.</exception>
    /// <exception cref="InvalidDataException">The operation failed with InvalidDataException.</exception>
    internal static async ValueTask<byte[]> ReadFrameAsync(Stream stream, CancellationToken cancellationToken)
    {
        var header = new byte[4];
        await stream.ReadExactlyAsync(header, cancellationToken).ConfigureAwait(false);
        var length = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (length <= 0 || length > MaximumFrameLength)
        {
            throw new InvalidDataException("Invalid frame length.");
        }

        var payload = new byte[length];
        await stream.ReadExactlyAsync(payload, cancellationToken).ConfigureAwait(false);
        return payload;
    }

    /// <summary>Performs the bounded protocol operation.</summary>
    /// <param name="stream">The stream.</param>
    /// <param name="payload">The payload.</param>
    /// <param name="cancellationToken">The cancellationToken.</param>
    /// <returns>The operation result.</returns>
    /// <exception cref="ArgumentNullException">The operation failed with ArgumentNullException.</exception>
    /// <exception cref="InvalidOperationException">The operation failed with InvalidOperationException.</exception>
    /// <exception cref="InvalidDataException">The operation failed with InvalidDataException.</exception>
    internal static async ValueTask WriteFrameAsync(Stream stream, ReadOnlyMemory<byte> payload, CancellationToken cancellationToken)
    {
        if (payload.IsEmpty || payload.Length > MaximumFrameLength)
        {
            throw new InvalidDataException("Invalid frame length.");
        }

        var header = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(header, payload.Length);
        await stream.WriteAsync(header, cancellationToken).ConfigureAwait(false);
        await stream.WriteAsync(payload, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }
}
