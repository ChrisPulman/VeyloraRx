// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:property TargetFramework=net11.0-windows
#:property PublishAot=true
#:property AllowUnsafeBlocks=true

using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;

// Read-only sampling of a specific published VeyloraRx process. Never launch or stop the shell.
const int Usage = 2;

const int IntervalMilliseconds = 1000;

const int Intervals = 15;

var output = Console.Out;

if (args.Length != 1 || !int.TryParse(args[0], CultureInfo.InvariantCulture, out var pid) || pid <= 0)
{
    output.WriteLine("Usage: ProfileDesktop <VeyloraRx process ID>");
    return Usage;
}

using var host = Process.GetProcessById(pid);

if (!host.ProcessName.Equals("VeyloraRx", StringComparison.OrdinalIgnoreCase))
{
    output.WriteLine("The selected process is not VeyloraRx.");
    return Usage;
}

var handle = host.Handle;

var startCpu = host.TotalProcessorTime;

var start = Stopwatch.GetTimestamp();

output.WriteLine("elapsed_ms,cpu_ms,private_bytes,working_set_bytes,handles,gdi_objects,user_objects");

for (var i = 0; i <= Intervals; i++)
{
    if (i > 0)
    {
        Thread.Sleep(IntervalMilliseconds);
    }

    host.Refresh();
    if (host.HasExited)
    {
        return 1;
    }

    var elapsed = Stopwatch.GetElapsedTime(start);
    var cpu = host.TotalProcessorTime - startCpu;
    var gdi = VeyloraRx.Tools.ProfileDesktop.NativeMethods.GetGuiResources(handle, 0);
    var user = VeyloraRx.Tools.ProfileDesktop.NativeMethods.GetGuiResources(handle, 1);
    output.WriteLine(string.Create(
        CultureInfo.InvariantCulture,
        $"{elapsed.TotalMilliseconds:F2},{cpu.TotalMilliseconds:F2},{host.PrivateMemorySize64},{host.WorkingSet64},{host.HandleCount},{gdi},{user}"));
}

return 0;

namespace VeyloraRx.Tools
{
    /// <summary>Read-only native resource counters for the sampled shell process.</summary>
    internal static partial class ProfileDesktop
    {
        /// <summary>Declares the Windows counter boundary.</summary>
        internal static partial class NativeMethods
        {
            /// <summary>Reads GDI or USER objects owned by the selected process.</summary>
            /// <param name="process">Borrowed handle to the sampled shell.</param>
            /// <param name="flags">Object category.</param>
            /// <returns>The current object count.</returns>
            [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
            [LibraryImport("user32.dll")]
            internal static partial uint GetGuiResources(nint process, uint flags);
        }
    }
}
