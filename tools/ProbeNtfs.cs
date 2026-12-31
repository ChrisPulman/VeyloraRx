// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:project ../src/VeyloraRx.Ntfs/VeyloraRx.Ntfs.csproj
#:project ../src/VeyloraRx.Search/VeyloraRx.Search.csproj
#:property TargetFramework=net11.0-windows
#:property PublishAot=true

using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using VeyloraRx.Ntfs;
using VeyloraRx.Search;

var log = Console.Out;

const int Usage = 2;

if (args is ["--links", var file])
{
    try
    {
        const int DrivePrefix = 2;
        if (file.Length <= DrivePrefix || file[1] != ':' || NtfsAccess.Resolve(file[0], file.AsSpan(DrivePrefix)) is not { } expected)
        {
            log.WriteLine("Cannot verify local file identity or ancestor access.");
            return 1;
        }

        var names = 0;
        NtfsAccess.VisitVerified(file, expected, _ => names++, CancellationToken.None);
        log.WriteLine($"Local link count {names}.");
        return 0;
    }
    catch (Win32Exception error)
    {
        log.WriteLine($"Link enumeration unavailable with Windows error {error.NativeErrorCode}.");
        return 1;
    }
}

if (args is not [{ Length: 1 } letter] || !char.IsAsciiLetter(letter[0]))
{
    log.WriteLine("Supply one local drive letter or --links followed by a local file path.");
    return Usage;
}

const uint Query = 0x900F4;

const uint ReadUnprivileged = 0x903AB;

const int Block = 64 * 1024;

const int HeaderFields = 16;

const int HeaderMinimum = 32;

const long Version = 0x00020002;

var output = new byte[Block];

try
{
    using var volume = new NtfsVolume(letter[0], false);
    Span<long> header = stackalloc long[HeaderFields];
    if (volume.Read(Query, [], MemoryMarshal.AsBytes(header)) < HeaderMinimum)
    {
        throw new InvalidDataException("Truncated journal header.");
    }

    Span<long> request = [header[1], uint.MaxValue, 0, 0, header[0], Version];
    var size = volume.Read(ReadUnprivileged, MemoryMarshal.AsBytes(request), output);
    var count = 0;
    var named = 0;
    _ = NtfsRecords.Visit(
        output.AsSpan(0, size),
        (_, _, _, _, _, name) =>
        {
            count++;
            if (!name.IsEmpty)
            {
                named++;
            }
        },
        CancellationToken.None);
    log.WriteLine($"Unprivileged journal sample {count} records, {named} named.");
    const int Next = 2;
    const int LowestValid = 3;
    var saved = (header[0], Math.Max(header[1], header[LowestValid]));
    var feed = new NtfsFeed(volume.Read);
    var timer = Stopwatch.StartNew();
    var provisional = feed.HasOnlyDataChanges(saved, header[Next], CancellationToken.None);
    log.WriteLine($"Bounded data-only check {timer.Elapsed.TotalMilliseconds:F2} ms, provisional reuse {provisional}.");
}
catch (Win32Exception error)
{
    log.WriteLine($"Journal unavailable with Windows error {error.NativeErrorCode}.");
}

try
{
    using var volume = new NtfsVolume(letter[0], true);
    var feed = new NtfsFeed(volume.Read);
    var timer = Stopwatch.StartNew();
    var root = NtfsAccess.ResolveDirectory(letter[0], @"\");
    if (root is not { } identity)
    {
        log.WriteLine("Cannot verify the NTFS root.");
        return 1;
    }

    var index = new NtfsIndex(feed, identity.Reference);
    _ = index.Refresh(CancellationToken.None);
    log.WriteLine($"MFT and catch-up completed in {timer.ElapsedMilliseconds} ms.");
    var image = index.BuildImage(letter[0], identity.Serial, static paths => DrivePage.Create(paths).Data, CancellationToken.None);
    log.WriteLine($"Verified and packed {image.Pages.Length} pages in {timer.ElapsedMilliseconds} ms including capture.");
}
catch (InvalidDataException)
{
    log.WriteLine("Index changed or could not be reconciled. Discarding the generation.");
}
catch (Win32Exception error)
{
    log.WriteLine($"MFT unavailable with Windows error {error.NativeErrorCode}. Directory enumeration remains available.");
}

return 0;
