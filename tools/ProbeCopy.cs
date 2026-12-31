// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:project ../src/VeyloraRx.Windows/VeyloraRx.Windows.csproj
#:property TargetFramework=net11.0-windows
#:property PublishAot=true

using System.Diagnostics;
using System.Runtime.CompilerServices;
using VeyloraRx.Windows;

const int Interrupted = 23;

const int Count = 512;

const int Timeout = 30_000;

const string Pattern = ".VeyloraRx-*.partial";

if (RuntimeFeature.IsDynamicCodeSupported)
{
    throw new InvalidOperationException("Publish the copy probe with Native AOT.");
}

var id = args.Length == 0 ? Guid.NewGuid() : Guid.ParseExact(args[0], "N");

var root = Path.Join(Path.GetTempPath(), $"VeyloraRx-Copy-{id:N}");

var source = Path.Join(root, "source");

var output = Path.Join(root, "output");

var final = Path.Join(output, "source");

if (args.Length != 0)
{
    var copying = new Thread(() => ExplorerFiles.Copy(source, output, CancellationToken.None));
    copying.Start();
    while (copying.IsAlive)
    {
        var staging = Directory.GetDirectories(output, Pattern);
        if (staging.Length == 1 && Directory.GetFiles(staging[0]).Length > 1)
        {
            // End this synthetic worker process without running transfer cleanup.
            Environment.Exit(Interrupted);
        }

        _ = Thread.Yield();
    }

    return 1;
}

var log = Console.Out;

log.WriteLine($"Retained synthetic copy fixture in {root}");

_ = Directory.CreateDirectory(source);

_ = Directory.CreateDirectory(output);

for (var index = 0; index < Count; index++)
{
    File.WriteAllText(Path.Join(source, $"{index}.txt"), $"fixture {index}");
}

var info = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, CreateNoWindow = true };

info.ArgumentList.Add(id.ToString("N"));

using var child = Process.Start(info)!;

Require(child.WaitForExit(Timeout) && child.WaitForExitStatus().ExitCode == Interrupted);

Require(!Path.Exists(final));

var partials = Directory.GetDirectories(output, Pattern);

Require(partials.Length == 1);

var retained = partials[0];

var before = Directory.GetFiles(retained);

Require(before.Length > 0 && before.Length < Count);

ExplorerFiles.Copy(source, output, CancellationToken.None);

Require(Directory.GetFiles(final).Length == Count && Directory.GetFiles(retained).Length == before.Length);

for (var index = 0; index < Count; index++)
{
    var leaf = $"{index}.txt";
    var expected = $"fixture {index}";
    Require(File.ReadAllText(Path.Join(source, leaf)) == expected);
    Require(File.ReadAllText(Path.Join(final, leaf)) == expected);
}

log.WriteLine($"PASS interrupted after {before.Length} entries, final name absent, retry published {Count} verified files and retained the partial tree.");

return 0;

static void Require(bool success)
{
    if (!success)
    {
        throw new InvalidOperationException("Interrupted copy verification failed.");
    }
}
