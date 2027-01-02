// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using VeyloraRx.Recovery;

namespace VeyloraRx.Tools;

/// <summary>Validates Explorer state during cold repair on a disposable runner.</summary>
internal sealed partial class RecoveryProbe
{
    /// <summary>Exercises orphaned transactions using the packaged repair command.</summary>
    internal static partial class Scenarios
    {
        /// <summary>Checks the command and guard outcome while the packaged owner cannot pump messages.</summary>
        /// <param name="kind">Independent command under test.</param>
        /// <exception cref="TimeoutException">The request missed the active listener or waited for the full repair timeout.</exception>
        /// <exception cref="InvalidOperationException">The peer did not report the guard's verified outcome.</exception>
        internal static void RequestWhileStalled(StallKind kind)
        {
            const int BeforeWatchdog = 3000;
            const int BeforeRepairTimeout = 5000;
            var name = JournalName(WindowsRecoveryJournalPlatform.JournalPath);
            using var request = EventWaitHandle.OpenExisting($"{name}.Reveal");
            using var completed = EventWaitHandle.OpenExisting($"{name}.Restored");
            using var incomplete = EventWaitHandle.OpenExisting($"{name}.Incomplete");
            var command = kind == StallKind.RestoreCommand ? Repair : Safe;
            using var peer = Process.Start(new ProcessStartInfo(Preview(Host), command) { UseShellExecute = false })!;
            if (!request.WaitOne(BeforeWatchdog) || !peer.WaitForExit(BeforeRepairTimeout))
            {
                throw new TimeoutException($"Stalled {command} did not complete promptly.");
            }

            var withdrawn = completed.WaitOne(0);
            var exit = peer.WaitForExitStatus().ExitCode;
            if (withdrawn == incomplete.WaitOne(0) || exit != (withdrawn ? 0 : 1))
            {
                throw new InvalidOperationException($"Stalled {command} returned {exit} with withdrawal={withdrawn}.");
            }
        }

        /// <summary>Interrupts startup and then verifies cold repair of an orphaned transaction.</summary>
        /// <param name="log">Probe output.</param>
        /// <param name="command">Independent repair or a second safe launch.</param>
        /// <exception cref="InvalidOperationException">The packaged process returned an unexpected result.</exception>
        private static void VerifyColdRepair(TextWriter log, string command)
        {
            var baseline = Capture();
            var path = Path.GetFullPath(WindowsRecoveryJournalPlatform.JournalPath);
            using var barrier = JournalBarrier(path);
            if (!barrier.WaitOne(0))
            {
                throw new InvalidOperationException("The recovery journal is already busy.");
            }

            using var host = Process.Start(new ProcessStartInfo(Preview(Host)) { UseShellExecute = false })!;
            try
            {
                using var peer = InterruptStartup(host, barrier, new(Preview(Host), command) { UseShellExecute = false });
                CheckPeer(peer, command);
                WaitForHost(host, Revealed);
                baseline.WaitForRecovery();
                log.WriteLine($"Verified independent Reveal via {command} during packaged startup.");

                Expect(0, Success, Resume, Resume);
                Expect(0, Success, Takeover, Status);
                using var guard = GuardChild.Open(host, Preview(Host));
                var journal = baseline.CheckHidden(host);
                StopPair(host, guard, barrier);
                if (!baseline.OriginalVisibility(false) || !journal.AsSpan().SequenceEqual(File.ReadAllBytes(path)))
                {
                    throw new InvalidOperationException("Expected both peers gone with an intact orphaned transaction.");
                }

                if (command == Safe)
                {
                    VerifySafeRestart(baseline, log);
                    return;
                }

                var start = Stopwatch.GetTimestamp();
                RunPeer(Repair);
                baseline.WaitForRecovery();
                log.WriteLine($"Cold repair recovered {baseline.Count} Explorer taskbars after losing both peers in {Stopwatch.GetElapsedTime(start).TotalMilliseconds:F0} ms.");
                RunPeer(Repair);
                baseline.WaitForRecovery();
            }
            catch
            {
                if (!host.HasExited)
                {
                    host.Kill();
                    _ = host.WaitForExit(WaitMilliseconds);
                }

                RunPeer(Repair);
                throw;
            }
        }

        /// <summary>Checks both independent copies with competing packaged repair processes.</summary>
        /// <param name="log">Hosted job output.</param>
        /// <param name="primary">Damage the first record when true, otherwise the mirror.</param>
        /// <exception cref="InvalidDataException">Retry replaced or changed the diagnostic record.</exception>
        private static void VerifyDamagedRepair(TextWriter log, bool primary)
        {
            var baseline = Capture();
            var path = Path.GetFullPath(WindowsRecoveryJournalPlatform.JournalPath);
            var folder = Path.GetDirectoryName(path)!;
            var pattern = $"{Path.GetFileName(path)}.damaged.*";
            var previous = Directory.GetFiles(folder, pattern);
            using var barrier = JournalBarrier(path);
            using var host = Process.Start(new ProcessStartInfo(Preview(Host)) { UseShellExecute = false })!;
            try
            {
                WaitForHost(host, Takeover);
                using var guard = GuardChild.Open(host, Preview(Host));
                var journal = baseline.CheckHidden(host);
                StopPair(host, guard, barrier);
                var start = Stopwatch.GetTimestamp();
                RaceRepairs(baseline, barrier, path, journal, primary);
                baseline.WaitForRecovery();
                baseline.RequireWorkArea(false);
                var elapsed = Stopwatch.GetElapsedTime(start);
                var evidence = CheckEvidence(folder, pattern, previous, journal);
                RunPeer(Repair);
                baseline.WaitForRecovery();
                baseline.RequireWorkArea(false);
                if (CheckEvidence(folder, pattern, previous, journal) != evidence)
                {
                    throw new InvalidDataException("Repeated repair replaced the retained evidence.");
                }

                log.WriteLine($"Verified competing repairs with a damaged {(primary ? "primary" : "mirror")} in {elapsed.TotalMilliseconds:F1} ms, restored work areas and retained evidence.");
            }
            catch
            {
                if (!host.HasExited)
                {
                    host.Kill();
                    _ = host.WaitForExit(WaitMilliseconds);
                }

                RunPeer(Repair);
                throw;
            }
        }

        /// <summary>Creates the session journal gate used by both native peers.</summary>
        /// <param name="path">Absolute session path.</param>
        /// <returns>A mutex owned by the caller after acquisition.</returns>
        private static Mutex JournalBarrier(string path) => new(false, JournalName(path));

        /// <summary>Derives the shared session prefix for this packaged journal.</summary>
        /// <param name="path">Absolute session path.</param>
        /// <returns>Kernel object prefix.</returns>
        private static string JournalName(string path)
        {
            var key = SHA256.HashData(Encoding.UTF8.GetBytes(path.ToUpperInvariant()));
            return $@"Local\VeyloraRx.Journal.{Convert.ToHexString(key)}";
        }

        /// <summary>Starts both commands behind the held journal mutex before allowing either to replay.</summary>
        /// <param name="baseline">Exact Explorer window identities.</param>
        /// <param name="barrier">Shared session journal mutex.</param>
        /// <param name="path">Test-owned transaction.</param>
        /// <param name="journal">Validated bytes, updated to match the injected fault.</param>
        /// <param name="primary">Whether the first record should be damaged.</param>
        /// <exception cref="InvalidOperationException">The orphaned transaction was not exclusively available.</exception>
        private static void RaceRepairs(RecoveryProbe baseline, Mutex barrier, string path, byte[] journal, bool primary)
        {
            var repair = new ProcessStartInfo(Preview(Host), Repair) { UseShellExecute = false };
            using var first = new Process { StartInfo = repair };
            using var second = new Process { StartInfo = repair };
            if (!barrier.WaitOne(WaitMilliseconds))
            {
                throw new InvalidOperationException("Cannot acquire the orphaned journal.");
            }

            try
            {
                if (!baseline.OriginalVisibility(false))
                {
                    throw new InvalidOperationException("Taskbars changed before fault injection.");
                }

                DamageRecord(path, journal, primary);
                _ = first.Start();
                _ = second.Start();
            }
            finally
            {
                barrier.ReleaseMutex();
            }

            CheckPeer(first, Repair);
            CheckPeer(second, Repair);
        }

        /// <summary>Changes only one format byte of the just-verified orphan through an exclusive handle.</summary>
        /// <param name="path">Test-owned journal.</param>
        /// <param name="journal">Recorded bytes for this exact host.</param>
        /// <param name="primary">Select the first record or its mirror.</param>
        /// <exception cref="InvalidDataException">Another transaction replaced the test journal.</exception>
        private static void DamageRecord(string path, byte[] journal, bool primary)
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            var current = new byte[journal.Length];
            stream.ReadExactly(current);
            if (stream.Length != journal.Length || !current.AsSpan().SequenceEqual(journal))
            {
                throw new InvalidDataException("Refusing to modify an unrecognised transaction.");
            }

            var offset = primary ? 0 : journal.Length >> 1;
            journal[offset] ^= 1;
            stream.Position = offset;
            stream.WriteByte(journal[offset]);
            stream.Flush(true);
        }

        /// <summary>Identifies the single new diagnostic record without modifying prior evidence.</summary>
        /// <param name="folder">Recovery folder.</param>
        /// <param name="pattern">Diagnostic filename pattern for this session.</param>
        /// <param name="previous">Files present before this scenario.</param>
        /// <param name="journal">Expected damaged transaction.</param>
        /// <returns>Retained diagnostic file.</returns>
        /// <exception cref="InvalidDataException">Evidence is absent, duplicated or changed.</exception>
        private static string CheckEvidence(string folder, string pattern, string[] previous, byte[] journal)
        {
            var files = Directory.GetFiles(folder, pattern);
            var added = Array.Find(files, path => Array.IndexOf(previous, path) < 0);
            if (files.Length != previous.Length + 1 || added is null || !journal.AsSpan().SequenceEqual(File.ReadAllBytes(added)))
            {
                throw new InvalidDataException("Expected one new byte-identical damaged journal.");
            }

            return added;
        }
    }
}
