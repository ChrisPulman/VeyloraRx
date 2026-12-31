// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:project ../src/VeyloraRx.Ntfs/VeyloraRx.Ntfs.csproj
#:project ../src/VeyloraRx.Search/VeyloraRx.Search.csproj
#:property TargetFramework=net11.0-windows
#:property PublishAot=true

using System.Diagnostics;
using System.IO.Pipes;
using System.Security.Principal;
using VeyloraRx.Ntfs;
using VeyloraRx.Search;

const int TimeoutSeconds = 15;

const int DrivePrefix = 2;

const int GuidSize = 16;

using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));

var drive = Environment.SystemDirectory[0];

var path = Path.Combine(Environment.SystemDirectory, "kernel32.dll");

if (args is ["--abandon", var pending] && Guid.TryParseExact(pending, "N", out var waiting))
{
    using var started = EventWaitHandle.OpenExisting(NtfsSession.Name(waiting));
    try
    {
        _ = await NtfsSession.OfferPagesAsync(
            waiting,
            (_, _, lifetime) =>
            {
                _ = started.Set();
                _ = lifetime.WaitHandle.WaitOne();
                lifetime.ThrowIfCancellationRequested();
                return null;
            },
            timeout.Token);
        return 1;
    }
    catch (OperationCanceledException) when (!timeout.IsCancellationRequested)
    {
        using var identity = WindowsIdentity.GetCurrent(true);
        return identity is null ? 0 : 1;
    }
}

if (args is ["--listen", var value] && Guid.TryParseExact(value, "N", out var id))
{
    var directory = $@"{Environment.SystemDirectory[DrivePrefix..]}\";
    var parent = NtfsAccess.ResolveDirectory(drive, directory).GetValueOrDefault();
    var file = NtfsAccess.Resolve(drive, $"{directory}kernel32.dll").GetValueOrDefault();
    using var account = WindowsIdentity.GetCurrent();
    var ok = await NtfsSession.OfferPagesAsync(
        id,
        (user, letter, token) =>
        {
            using var thread = WindowsIdentity.GetCurrent(true);
            var permitted = thread?.ImpersonationLevel == TokenImpersonationLevel.Impersonation
                && account.User is { } expected && user.Equals(expected)
                && NtfsAccess.VerifyBatch(letter, directory, parent, [("kernel32.dll", file.Reference)], token) == 1;
            if (!permitted)
            {
                return null;
            }

            using var volume = new NtfsVolume(drive, false);
            var checkpoint = new NtfsFeed(volume.Read).Checkpoint(token);
            return new NtfsImage(file.Serial, checkpoint, [DrivePage.Create([path]).Data]);
        },
        timeout.Token);
    return ok ? 0 : 1;
}

var endpoint = Guid.NewGuid();

var abandon = args is ["--disconnect"];

using var entered = new EventWaitHandle(false, EventResetMode.ManualReset, NtfsSession.Name(endpoint));

var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, CreateNoWindow = true, ArgumentList = { abandon ? "--abandon" : "--listen", endpoint.ToString("N") } };

using var child = Process.Start(start)!;

var pid = (uint)child.Id;

var session = (uint)child.SessionId;

await using var discovery = Connect(endpoint, TokenImpersonationLevel.Identification);

await discovery.ConnectAsync(timeout.Token);

if (!NtfsClient.IsServer(discovery.SafePipeHandle, pid, session) || child.HasExited)
{
    return 1;
}

var buffer = new byte[GuidSize];

await discovery.ReadExactlyAsync(buffer, timeout.Token);

if (child.HasExited || NtfsClient.IsServer(discovery.SafePipeHandle, (uint)Environment.ProcessId, session))
{
    return 1;
}

await using var request = Connect(new(buffer), TokenImpersonationLevel.Impersonation);

await request.ConnectAsync(timeout.Token);

if (!NtfsClient.IsServer(request.SafePipeHandle, pid, session) || child.HasExited)
{
    return 1;
}

await request.WriteAsync(System.Text.Encoding.ASCII.GetBytes($"VRX1{drive}"), timeout.Token);

if (abandon)
{
    if (!entered.WaitOne(TimeSpan.FromSeconds(TimeoutSeconds)))
    {
        return 1;
    }

    var began = Stopwatch.GetTimestamp();
    await discovery.DisposeAsync();
    var cancelled = await child.WaitForExitStatusAsync(timeout.Token);
    if (cancelled.ExitCode != 0 || await request.ReadAsync(buffer, timeout.Token) != 0)
    {
        return 1;
    }

    await Console.Out.WriteLineAsync($"Discovery closure cancelled the child builder in {Stopwatch.GetElapsedTime(began).TotalMilliseconds:F2} ms including process exit. No private response.");
    return 0;
}

await request.ReadExactlyAsync(buffer.AsMemory(0, 1), timeout.Token);

if (buffer[0] != 1)
{
    return 1;
}

const int Budget = 4096;

var image = await NtfsImage.ReadAsync(request, Budget, timeout.Token);

var delivered = await child.WaitForExitStatusAsync(timeout.Token);

var matches = new List<string>();

DrivePage.Load(image.Pages[0], Path.GetPathRoot(path)!).Search("kernel32", matches, 1);

if (delivered.ExitCode != 0 || matches.Count != 1 || matches[0] != path || image.Serial != NtfsAccess.Resolve(drive, path.AsSpan(DrivePrefix))?.Serial)
{
    return 1;
}

var log = Console.Out;

await log.WriteLineAsync("Verified the child PID and session on both pipes. Rejected the parent PID. Verified NTFS batch, volume and packed search result.");

return 0;

static NamedPipeClientStream Connect(Guid endpoint, TokenImpersonationLevel level) =>
    new(".", NtfsSession.Name(endpoint), NtfsSession.ClientRights, PipeOptions.Asynchronous, level, HandleInheritability.None);
