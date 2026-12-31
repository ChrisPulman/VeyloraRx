// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:project ../src/VeyloraRx.Ipc/VeyloraRx.Ipc.csproj
#:property TargetFramework=net11.0-windows
#:property PublishAot=true

using System.Diagnostics;
using System.Globalization;
using VeyloraRx.Ipc;

// Opt in explicitly. Each sample leaves one window open in an existing alongside session.
const int Samples = 3;

const int SettleMilliseconds = 750;

const int Usage = 2;

if (args is not ["--open-three", var report])
{
    await Console.Error.WriteLineAsync("Usage: ProfileExplorer --open-three <new CSV path>").ConfigureAwait(false);
    return Usage;
}

var status = await IpcClient.SendAsync(new(1, "probe-status", "status", []), CancellationToken.None).ConfigureAwait(false);

if (status.Status != "ok" || status.Result != "alongside")
{
    await Console.Error.WriteLineAsync("Start a dedicated VeyloraRx --safe session first.").ConfigureAwait(false);
    return Usage;
}

await using var output = new StreamWriter(new FileStream(report, FileMode.CreateNew, FileAccess.Write, FileShare.Read));

await output.WriteLineAsync("sample,request_to_reply_ms").ConfigureAwait(false);

for (var sample = 1; sample <= Samples; sample++)
{
    await Task.Delay(SettleMilliseconds).ConfigureAwait(false);
    var request = new IpcRequest(1, $"probe-window-{sample}", "files", ["window"]);
    var start = Stopwatch.GetTimestamp();
    var response = await IpcClient.SendAsync(request, CancellationToken.None).ConfigureAwait(false);
    var elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    if (response.Status != "ok" || response.Result != "files")
    {
        return 1;
    }

    await output.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"{sample},{elapsed:F3}")).ConfigureAwait(false);
    await output.FlushAsync().ConfigureAwait(false);
}

return 0;
