// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:project ../src/VeyloraRx.Ntfs/VeyloraRx.Ntfs.csproj
#:property TargetFramework=net11.0-windows
#:property PublishAot=true

using System.IO.Pipes;
using System.Security.Principal;
using VeyloraRx.Ntfs;

const int TimeoutSeconds = 10;

const int DrivePrefix = 2;

var log = Console.Out;

using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));

using var owner = WindowsIdentity.GetCurrent();

var drive = Environment.SystemDirectory[0];

var directory = $@"{Environment.SystemDirectory[DrivePrefix..]}\";

var parent = NtfsAccess.ResolveDirectory(drive, directory).GetValueOrDefault();

var file = NtfsAccess.Resolve(drive, $"{directory}kernel32.dll").GetValueOrDefault();

foreach (var level in new[] { TokenImpersonationLevel.Identification, TokenImpersonationLevel.Impersonation })
{
    var endpoint = Guid.NewGuid();
    var server = NtfsSession.ServeAsync(
        endpoint,
        (user, letter, token) =>
        {
            using var thread = WindowsIdentity.GetCurrent(true);
            return thread?.ImpersonationLevel == TokenImpersonationLevel.Impersonation
                && owner.User is { } expected && user.Equals(expected)
                && NtfsAccess.VerifyBatch(letter, directory, parent, [("kernel32.dll", file.Reference)], token) == 1;
        },
        timeout.Token);
    if (server.IsCompleted)
    {
        _ = await server;
        return 1;
    }

    await using var client = new NamedPipeClientStream(".", NtfsSession.Name(endpoint), NtfsSession.ClientRights, PipeOptions.Asynchronous, level, HandleInheritability.None);
    await client.ConnectAsync(timeout.Token);
    await client.WriteAsync(System.Text.Encoding.ASCII.GetBytes($"VRX1{drive}"), timeout.Token);
    try
    {
        if (!await server || level != TokenImpersonationLevel.Impersonation)
        {
            return 1;
        }

        await log.WriteLineAsync("Local caller verified a file batch under an impersonation token.");
    }
    catch (UnauthorizedAccessException) when (level == TokenImpersonationLevel.Identification)
    {
        await log.WriteLineAsync("Identification-only caller rejected.");
    }
}

return 0;
