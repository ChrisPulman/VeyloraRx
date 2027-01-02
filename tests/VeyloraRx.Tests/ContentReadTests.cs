// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace VeyloraRx.Tests;

/// <summary>Checks search lifetime at deterministic I/O boundaries.</summary>
public sealed class ContentReadTests
{
    /// <summary>Initial scanner window.</summary>
    private const int Block = 4096;

    /// <summary>Literal in the final read.</summary>
    private const string Target = "🌍needle";

    /// <summary>Stops at a short read, a full matching block, read-ahead or EOF.</summary>
    /// <param name="prefix">Padding before the literal.</param>
    /// <param name="chunk">Maximum bytes per read.</param>
    /// <param name="stop">Read during which the request ends.</param>
    /// <returns>Verification task.</returns>
    [Test]
    [Arguments(0, 1, 1)]
    [Arguments(Block, Block, 2)]
    [Arguments(0, Block, 2)]
    [Arguments(Block - 10, Block, 1)]
    public async Task StopsImmediately(int prefix, int chunk, int stop)
    {
        var bytes = Encoding.UTF8.GetBytes($"{new string('x', prefix)}{Target}");
        await using var replaced = new FragmentedStream(bytes, chunk);
        await Assert.That(TextFileSearch.Find(replaced, [Target], Target.Length, () => replaced.Reads >= stop, CancellationToken.None)).IsFalse();
        await Assert.That(replaced.Reads).IsEqualTo(stop);

        using var lifetime = new CancellationTokenSource();
        await using var cancelled = new FragmentedStream(bytes, chunk, stop, lifetime);
        await Assert.That(() => TextFileSearch.Find(cancelled, [Target], Target.Length, static () => false, lifetime.Token)).Throws<OperationCanceledException>();
        await Assert.That(cancelled.Reads).IsEqualTo(stop);
    }

    /// <summary>Stops between decode blocks even when the next bytes are already buffered.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task ReplacedDuringDecode()
    {
        const int Blocks = 2;
        var data = Encoding.UTF8.GetBytes($"{new string('x', Blocks * Block)}{Target}");
        await using var stream = new FragmentedStream(data, data.Length);
        var finishedWindow = false;
        bool Obsolete()
        {
            if (stream.Position != stream.Length)
            {
                return false;
            }

            if (stream.Reads == Blocks)
            {
                return false;
            }

            var previous = finishedWindow;
            finishedWindow = true;
            return previous;
        }

        await Assert.That(TextFileSearch.Find(stream, [Target], Target.Length, Obsolete, CancellationToken.None)).IsFalse();
        await Assert.That(finishedWindow).IsTrue();
    }

    /// <summary>Reassembles split byte order marks and a scalar across decoder windows.</summary>
    /// <param name="wide">Whether to use UTF-16 in place of UTF-8.</param>
    /// <returns>Verification task.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task SplitReads(bool wide)
    {
        var encoding = wide ? Encoding.Unicode : Encoding.UTF8;
        const int Utf16Prefix = (Block / sizeof(char)) - 2;
        const int Utf8Prefix = Block - 4;
        var content = encoding.GetBytes($"{new string('x', wide ? Utf16Prefix : Utf8Prefix)}{Target}");
        byte[] bytes = [.. encoding.GetPreamble(), .. content];
        await using var stream = new FragmentedStream(bytes, 1);
        await Assert.That(TextFileSearch.Find(stream, [Target], Target.Length, static () => false, CancellationToken.None)).IsTrue();
        await Assert.That(stream.Reads).IsEqualTo(bytes.Length + 1);
    }

    /// <summary>Simulates partial device reads without timeouts or background threads.</summary>
    /// <param name="data">Encoded file.</param>
    /// <param name="chunk">Read limit.</param>
    /// <param name="stop">Optional cancellation read.</param>
    /// <param name="lifetime">Optional request lifetime.</param>
    private sealed class FragmentedStream(byte[] data, int chunk, int stop = 0, CancellationTokenSource? lifetime = null) : MemoryStream(data)
    {
        /// <summary>Gets the number of attempted reads.</summary>
        internal int Reads { get; private set; }

        /// <inheritdoc/>
        public override int Read(Span<byte> buffer)
        {
            var read = base.Read(buffer[..Math.Min(chunk, buffer.Length)]);
            Reads++;
            if (Reads == stop)
            {
                lifetime?.Cancel();
            }

            return read;
        }
    }
}
