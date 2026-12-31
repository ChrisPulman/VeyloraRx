// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:project ../src/VeyloraRx.Recovery/VeyloraRx.Recovery.csproj
#:property TargetFramework=net11.0-windows
#:property PublishAot=true

using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using VeyloraRx.Recovery;
using VeyloraRx.Tools;

// Read-only: resolve the actual primary taskbar and check its captured identity.
const int Checks = 1024;

const int Usage = 2;

var error = Console.Error;

var output = Console.Out;

if (RuntimeFeature.IsDynamicCodeSupported)
{
    error.WriteLine("Publish the taskbar identity probe with Native AOT before running it.");
    return Usage;
}

var window = ProbeTaskbarIdentity.FindWindow("Shell_TrayWnd", null);

if (window == 0)
{
    error.WriteLine("The primary taskbar window was not found.");
    return 1;
}

var identity = WindowsRecoveryJournalPlatform.Capture(window);

var platform = new WindowsRecoveryJournalPlatform();

for (var i = 0; i < Checks; i++)
{
    if (platform.Matches(identity))
    {
        continue;
    }

    error.WriteLine("Taskbar identity did not match during warmup.");
    return 1;
}

// Initialize the timing infrastructure before taking the allocation baseline.
_ = Stopwatch.GetElapsedTime(Stopwatch.GetTimestamp());

var allocated = GC.GetAllocatedBytesForCurrentThread();

var start = Stopwatch.GetTimestamp();

for (var i = 0; i < Checks; i++)
{
    if (platform.Matches(identity))
    {
        continue;
    }

    error.WriteLine("Taskbar identity did not match during measurement.");
    return 1;
}

var end = Stopwatch.GetTimestamp();

allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;

var elapsed = Stopwatch.GetElapsedTime(start, end);

output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"checks={Checks}, elapsed_ms={elapsed.TotalMilliseconds:F3}, allocated_bytes={allocated}"));

return 0;

namespace VeyloraRx.Tools
{
    /// <summary>Read-only access to the primary taskbar window.</summary>
    internal static partial class ProbeTaskbarIdentity
    {
        /// <summary>Finds a top-level window by class.</summary>
        /// <param name="className">Window class name.</param>
        /// <param name="windowName">Optional window title.</param>
        /// <returns>The window handle, or zero when absent.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("user32.dll", EntryPoint = "FindWindowW", StringMarshalling = StringMarshalling.Utf16)]
        internal static partial nint FindWindow(string className, string? windowName);
    }
}
