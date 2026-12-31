// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:project ../src/VeyloraRx.Windows/VeyloraRx.Windows.csproj
#:property TargetFramework=net11.0-windows
#:property PublishAot=true

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using VeyloraRx.Tools.Transfers;
using VeyloraRx.Windows;

TransferProfile.Run();

namespace VeyloraRx.Tools.Transfers
{
/// <summary>Compares synchronous file backends on an exclusively owned temporary corpus.</summary>
internal static partial class TransferProfile
{
    /// <summary>Measured repetitions for each operation/backend pair.</summary>
    private const int Samples = 30;

    /// <summary>Untimed repetitions for each operation/backend pair.</summary>
    private const int Warmups = 3;

    /// <summary>Small file length.</summary>
    private const int SmallSize = 4_096;

    /// <summary>Large file length.</summary>
    private const int LargeSize = 4_194_304;

    /// <summary>Compared backend count.</summary>
    private const int Backends = 2;

    /// <summary>Median rank.</summary>
    private const double Median = 0.50;

    /// <summary>Upper percentile rank.</summary>
    private const double Upper = 0.95;

    /// <summary>Diagnostic output.</summary>
    private static readonly TextWriter Output = Console.Out;

    /// <summary>Supported operations; intentionally excludes shell deletion.</summary>
    private enum Operation
    {
        /// <summary>Copies file content.</summary>
        Copy = 0,

        /// <summary>Moves to another directory on the same volume.</summary>
        Move = 1,

        /// <summary>Changes the leaf name in the same directory.</summary>
        Rename = 2,
    }

    /// <summary>Runs the diagnostic and removes only its own temporary directory.</summary>
    internal static void Run()
    {
        var root = Directory.CreateTempSubdirectory("VeyloraRx-transfer-profile-").FullName;
        try
        {
            Output.WriteLine($"Windows {Environment.OSVersion.Version}; {RuntimeInformation.ProcessArchitecture}; "
                + $"runtime {RuntimeInformation.FrameworkDescription}; dynamic code {RuntimeFeature.IsDynamicCodeSupported}");
            Output.WriteLine($"Native AOT transfer comparison; {Warmups} warmups and {Samples} measured samples/backend/case; "
                + "alternating backend order per pass; sequential single-file operations.");
            Output.WriteLine("Timing: synchronous API call through return, including VeyloraRx validation/native callbacks or SHFileOperationW setup/marshalling. "
                + "Corpus generation, destination reset, byte validation and cleanup excluded. Nearest-rank p50/p95; "
                + "managed bytes measured on calling thread only, excluding native allocations.");
            Output.WriteLine("Shell backend: SHFileOperationW with FOF_SILENT | FOF_NOCONFIRMATION | FOF_NOERRORUI; "
                + "unique trusted paths, no overwrite/collision and no shell delete operation. This does not measure Windows Explorer UI performance.");
            foreach (var size in new[] { SmallSize, LargeSize })
            {
                var content = new byte[size];
                for (var index = 0; index < content.Length; index++)
                {
                    content[index] = unchecked((byte)index);
                }

                foreach (var operation in new[] { Operation.Copy, Operation.Move, Operation.Rename })
                {
                    Profile(root, content, operation);
                }
            }

            Output.WriteLine("Validation passed: every destination matched all source bytes; copy preserved source; "
                + "move/rename removed source. All operations used one temporary volume.");
            Output.WriteLine("Limitations: one machine/run; warm cached local storage; metadata/security/filter-driver costs vary; "
                + "no flush-to-disk durability, cold-cache, directory, cancellation, conflict or cross-volume comparison. "
                + "Timings are observations, not performance guarantees.");
        }
        finally
        {
            Directory.Delete(root, true);
        }

        Output.WriteLine("Owned temporary workspace removed.");
    }

    /// <summary>Measures both backends against identical file contents.</summary>
    /// <param name="root">Owned workspace.</param>
    /// <param name="content">Deterministic file content.</param>
    /// <param name="operation">Operation under comparison.</param>
    /// <exception cref="InvalidOperationException">Result validation failed.</exception>
    private static void Profile(string root, byte[] content, Operation operation)
    {
        var sourceFolder = Directory.CreateDirectory(Path.Combine(root, "source")).FullName;
        var targetFolder = Directory.CreateDirectory(Path.Combine(root, "target")).FullName;
        var source = Path.Combine(sourceFolder, "payload.bin");
        var target = operation == Operation.Rename ? Path.Combine(sourceFolder, "renamed.bin") : Path.Combine(targetFolder, "payload.bin");
        var times = new[] { new double[Samples], new double[Samples] };
        var allocations = new long[Backends];
        for (var pass = -Warmups; pass < Samples; pass++)
        {
            for (var turn = 0; turn < Backends; turn++)
            {
                var backend = (turn + pass + Warmups) % Backends;
                File.WriteAllBytes(source, content);
                var allocationStart = GC.GetAllocatedBytesForCurrentThread();
                var start = Stopwatch.GetTimestamp();
                Execute(backend, operation, source, target, targetFolder);
                var elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                var allocated = GC.GetAllocatedBytesForCurrentThread() - allocationStart;
                if (!File.ReadAllBytes(target).AsSpan().SequenceEqual(content) || File.Exists(source) != (operation == Operation.Copy))
                {
                    throw new InvalidOperationException("Transfer result differs from the expected complete file state.");
                }

                if (pass >= 0)
                {
                    times[backend][pass] = elapsed;
                    allocations[backend] += allocated;
                }

                File.Delete(target);
                File.Delete(source);
            }
        }

        for (var backend = 0; backend < Backends; backend++)
        {
            Array.Sort(times[backend]);
            var label = backend == 0 ? "VeyloraRx ExplorerFiles" : "Windows SHFileOperationW";
            Output.WriteLine($"{operation}, {content.Length:N0} bytes, {label}: "
                + $"p50 {times[backend][(int)Math.Ceiling(Samples * Median) - 1]:F3} ms; "
                + $"p95 {times[backend][(int)Math.Ceiling(Samples * Upper) - 1]:F3} ms; mean managed {allocations[backend] / Samples:N0} B/op.");
        }
    }

    /// <summary>Invokes one synchronous backend operation.</summary>
    /// <param name="backend">Zero for VeyloraRx, one for shell.</param>
    /// <param name="operation">Requested operation.</param>
    /// <param name="source">Owned source.</param>
    /// <param name="target">Absent destination.</param>
    /// <param name="targetFolder">Existing destination folder.</param>
    /// <exception cref="InvalidOperationException">The shell operation failed.</exception>
    private static unsafe void Execute(int backend, Operation operation, string source, string target, string targetFolder)
    {
        if (backend == 0)
        {
            switch (operation)
            {
                case Operation.Copy:
                {
                    ExplorerFiles.Copy(source, targetFolder, CancellationToken.None);
                    break;
                }

                case Operation.Move:
                {
                    ExplorerFiles.Move(source, targetFolder, CancellationToken.None);
                    break;
                }

                case Operation.Rename:
                {
                    ExplorerFiles.Rename(source, Path.GetFileName(target));
                    break;
                }
            }

            return;
        }

        // Explicit extra null terminators form the required double-null path lists.
        fixed (char* from = source + '\0')
        {
            fixed (char* to = target + '\0')
            {
                Shell(from, to, operation);
            }
        }
    }

    /// <summary>Builds the x64 SHFILEOPSTRUCTW layout in bounded stack storage.</summary>
    /// <param name="source">Double-null source list.</param>
    /// <param name="target">Double-null target list.</param>
    /// <param name="operation">Requested operation.</param>
    /// <exception cref="InvalidOperationException">The shell operation failed.</exception>
    private static unsafe void Shell(char* source, char* target, Operation operation)
    {
        const int structureSize = 56;
        const int functionOffset = 8;
        const int sourceOffset = 16;
        const int targetOffset = 24;
        const int flagsOffset = 32;
        const int abortedOffset = 36;
        const ushort silentFlags = 0x0004 | 0x0010 | 0x0400;
        const uint copyFunction = 2;
        const uint moveFunction = 1;
        const uint renameFunction = 4;
        Span<byte> storage = stackalloc byte[structureSize];
        storage.Clear();
        fixed (byte* request = storage)
        {
            *(uint*)(request + functionOffset) = operation switch { Operation.Copy => copyFunction, Operation.Move => moveFunction, _ => renameFunction };
            *(char**)(request + sourceOffset) = source;
            *(char**)(request + targetOffset) = target;
            *(ushort*)(request + flagsOffset) = silentFlags;
            var result = NativeMethods.SHFileOperationW(request);
            if (result != 0 || *(int*)(request + abortedOffset) != 0)
            {
                throw new InvalidOperationException($"SHFileOperationW failed: result {result}, aborted {*(int*)(request + abortedOffset)}.");
            }
        }
    }

    /// <summary>Native shell entry points.</summary>
    private static partial class NativeMethods
    {
        /// <summary>Performs a synchronous shell file operation.</summary>
        /// <param name="operation">Unicode native request structure.</param>
        /// <returns>The shell result code.</returns>
        [LibraryImport("shell32.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static unsafe partial int SHFileOperationW(byte* operation);
    }
}
}
