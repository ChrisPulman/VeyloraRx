// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:project ../src/VeyloraRx.Recovery/VeyloraRx.Recovery.csproj
#:property TargetFramework=net11.0-windows
#:property PublishAot=true

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using VeyloraRx.Recovery;
using VeyloraRx.Tools;

if (RuntimeFeature.IsDynamicCodeSupported)
{
    throw new InvalidOperationException("Publish this probe with Native AOT.");
}

const int Iterations = 2048;

const int Warmup = 64;

const int PageBytes = 4096;

const int GuardedMagic = 0x46525832;

const int Multiple = 8;

const int Maximum = 128;

const int ExplorerId = 2;

var log = Console.Out;

var folder = Directory.CreateTempSubdirectory("VeyloraRx-JournalProfile-");

log.WriteLine($"Retained synthetic fixtures in {folder.FullName}");

foreach (var count in new[] { 1, Multiple, Maximum })
{
    var file = Path.Join(folder.FullName, $"intent-{count}");
    using var page = new MemoryStream(PageBytes);
    using var writer = new BinaryWriter(page);
    writer.Write(GuardedMagic);
    writer.Write(1);
    writer.Write(1L);
    writer.Write(0);
    writer.Write(count);
    for (var index = 0; index < count; index++)
    {
        writer.Write(index + 1L);
        writer.Write(ExplorerId);
        writer.Write(1L);
        writer.Write(0);
        writer.Write(index != 0);
        writer.Write(false);
    }

    var bytes = page.GetBuffer().AsSpan();
    _ = SHA256.HashData(bytes[..^SHA256.HashSizeInBytes], bytes[^SHA256.HashSizeInBytes..]);
    using (var output = new FileStream(file, FileMode.CreateNew, FileAccess.Write))
    {
        output.Write(bytes);
        output.Write(bytes);
    }

    var journal = new RecoveryJournal(file);
    var platform = new ProfileJournal();
    for (var index = 0; index < Warmup; index++)
    {
        _ = journal.Recover(platform);
    }

    var allocated = GC.GetAllocatedBytesForCurrentThread();
    var start = Stopwatch.GetTimestamp();
    for (var index = 0; index < Iterations; index++)
    {
        if (journal.Recover(platform))
        {
            throw new InvalidOperationException("Live owner lost the transaction.");
        }
    }

    var elapsed = Stopwatch.GetElapsedTime(start);
    var total = GC.GetAllocatedBytesForCurrentThread() - allocated;
    if (platform.Checks != Warmup + Iterations)
    {
        throw new InvalidOperationException("Owner validation was skipped.");
    }

    log.WriteLine($"{count} taskbars, {total / Iterations} B/check, {elapsed.TotalMicroseconds / Iterations:F2} us/check");
}

namespace VeyloraRx.Tools
{
    /// <summary>Rejects every mutation and counts verified owner checks.</summary>
    internal sealed class ProfileJournal : IRecoveryJournalPlatform
    {
        /// <inheritdoc/>
        public int SessionId => 0;

        /// <summary>Gets the number of owner checks.</summary>
        internal int Checks { get; private set; }

        /// <inheritdoc/>
        public bool IsAlive(RecoveryOwner owner)
        {
            Checks++;
            return owner == new RecoveryOwner(1, 1, 0);
        }

        /// <inheritdoc/>
        public bool Matches(RecoveryWindowIdentity window) => throw new InvalidOperationException();

        /// <inheritdoc/>
        public bool SetVisible(RecoveryWindowIdentity window, bool visible) => throw new InvalidOperationException();
    }
}
