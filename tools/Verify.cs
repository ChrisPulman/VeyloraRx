// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Diagnostics;
using System.Globalization;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Xml.Linq;

// Run from the repository: dotnet run tools/Verify.cs [-- --coverage-only|--publish-only|--package]
const string coverageOnly = "--coverage-only";

const string publishOnly = "--publish-only";

const string package = "--package";

const string release = "Release";

var options = new HashSet<string>(args, StringComparer.Ordinal);

if (options.Contains("--help") || options.Contains("-h"))
{
    VeyloraRx.Tools.Verify.Log("Usage: dotnet run tools/Verify.cs [-- --coverage-only|--publish-only|--package]");
    return 0;
}

if (args.Length > 1 || (args.Length == 1 && args[0] is not (coverageOnly or publishOnly or package)))
{
    VeyloraRx.Tools.Verify.Log("Choose at most one of --coverage-only, --publish-only or --package.", true);
    return 1;
}

try
{
    var root = Directory.GetCurrentDirectory();
    while (!File.Exists(Path.Combine(root, "VeyloraRx.slnx")))
    {
        root = Directory.GetParent(root)?.FullName ?? throw new InvalidOperationException("Cannot find VeyloraRx.slnx above the current directory.");
    }

    var runId = Guid.NewGuid().ToString("N");
    if (!options.Contains(publishOnly))
    {
        Run(root, "build", "VeyloraRx.slnx", "-c", release);
        var testRoot = Path.Combine(root, "tests");
        var projects = new List<string>();
        foreach (var directory in Directory.GetDirectories(testRoot))
        {
            projects.AddRange(Directory.GetFiles(directory, "*.csproj"));
        }

        projects.Sort(StringComparer.Ordinal);
        if (projects.Count == 0)
        {
            throw new InvalidOperationException("No test projects found under tests/*/*.csproj.");
        }

        var reports = new List<string>();
        foreach (var project in projects)
        {
            var resultDir = Path.Combine(root, "artifacts", "coverage", runId, Path.GetFileNameWithoutExtension(project));
            _ = Directory.CreateDirectory(resultDir);
            RunWithReport(
                root,
                resultDir,
                "run",
                "--no-build",
                "-c",
                release,
                "--project",
                project,
                "--",
                "--coverage",
                "--coverage-settings",
                Path.Combine(root, "tools", "Coverage.config"),
                "--coverage-output-format",
                "cobertura",
                "--results-directory",
                resultDir);
            if (Path.GetFileNameWithoutExtension(project) == "VeyloraRx.Tests")
            {
                var isolated = Directory.CreateDirectory(Path.Join(resultDir, "isolated")).FullName;
                RunWithReport(
                    root,
                    isolated,
                    "run",
                    "--no-build",
                    "-c",
                    release,
                    "--project",
                    project,
                    "--",
                    "--treenode-filter",
                    "/*/*/*/ExplorerWindowRetention",
                    "--results-directory",
                    isolated);
                foreach (var sample in File.ReadAllText(Path.Join(isolated, "retention.txt")).TrimEnd().Split('|'))
                {
                    VeyloraRx.Tools.Verify.Log($"Explorer isolated {sample}");
                }

                foreach (var report in Directory.EnumerateFiles(resultDir, "scan-*.txt").Order(StringComparer.Ordinal))
                {
                    VeyloraRx.Tools.Verify.Log($"Explorer icons {File.ReadAllText(report).TrimEnd()}");
                }

                foreach (var suffix in new[] { ".txt", ".veytest" })
                {
                    foreach (var churn in new[] { false, true })
                    {
                        var report = Path.Join(resultDir, $"scroll-{churn}{suffix}.txt");
                        VeyloraRx.Tools.Verify.Log($"Explorer scroll {File.ReadAllText(report).TrimEnd()}");
                    }
                }
            }

            var found = Directory.GetFiles(resultDir, "*.cobertura.xml", SearchOption.AllDirectories);
            if (found.Length == 0)
            {
                throw new InvalidOperationException($"No coverage XML was produced for {project} in {resultDir}.");
            }

            reports.AddRange(found);
        }

        VeyloraRx.Tools.Verify.CheckCoverage(root, reports);
    }

    if (!options.Contains(coverageOnly))
    {
        var desktop = Publish(root, "VeyloraRx", runId);
        var client = Publish(root, "VeyloraRxCtl", runId);
        if (options.Contains(package))
        {
            var folder = $"artifacts/verified/{runId}";
            Run(root, "run", "tools/Package.cs", "--", desktop, client, folder);
            if (Environment.GetEnvironmentVariable("GITHUB_OUTPUT") is { Length: > 0 } outputFile)
            {
                File.AppendAllText(outputFile, $"archive={folder}/VeyloraRx-win-x64.zip{Environment.NewLine}");
            }
        }
    }

    return 0;
}
catch (Exception exception)
{
    VeyloraRx.Tools.Verify.Log(exception.Message, true);
    return 1;
}

static string Publish(string root, string name, string runId)
{
    var output = Path.Combine(root, "artifacts", "publish", name, runId);
    Run(root, "publish", Path.Combine("src", name, $"{name}.csproj"), "-c", release, "-r", "win-x64", "-o", output);
    var dlls = Directory.GetFiles(output, "*.dll", SearchOption.AllDirectories);
    if (dlls.Length != 0)
    {
        throw new InvalidOperationException($"Publish output for {name} contains DLLs:\n{string.Join('\n', dlls)}");
    }

    VeyloraRx.Tools.Verify.Log($"Verified zero DLLs in {output}");
    return output;
}

static void Run(string root, params string[] arguments) => RunWithReport(root, null, arguments);

static void RunWithReport(string root, string? directory, params string[] arguments)
{
    var start = new ProcessStartInfo("dotnet") { WorkingDirectory = root, UseShellExecute = false };
    if (directory is not null)
    {
        start.Environment["VEYLORARX_SCROLL_REPORT"] = directory;
    }

    foreach (var argument in arguments)
    {
        start.ArgumentList.Add(argument);
    }

    VeyloraRx.Tools.Verify.Log($"> dotnet {string.Join(' ', arguments)}");
    using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start dotnet.");
    var status = process.WaitForExitStatus();
    if (status.ExitCode != 0)
    {
        throw new InvalidOperationException($"dotnet {arguments[0]} failed: {status}.");
    }
}

namespace VeyloraRx.Tools
{
    /// <summary>Checks coverage produced by the verification command.</summary>
    internal static class Verify
    {
        /// <summary>Writes a message to the appropriate output stream.</summary>
        /// <param name="message">The message to write.</param>
        /// <param name="error">Whether to write to standard error.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static void Log(string message, bool error = false) => (error ? Console.Error : Console.Out).WriteLine(message);

        /// <summary>Checks the reports against every production source file.</summary>
        /// <param name="root">The repository root.</param>
        /// <param name="reports">The coverage reports.</param>
        /// <exception cref="InvalidOperationException">Thrown when <c>files.Count == 0</c>.</exception>
        internal static void CheckCoverage(string root, IEnumerable<string> reports)
        {
            var sourceRoot = Path.Combine(root, "src");
            var comparison = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
            var files = new Dictionary<string, Dictionary<int, (bool Hit, int Covered, int Total)>>(comparison);
            foreach (var file in Directory.GetFiles(sourceRoot, "*.cs", SearchOption.AllDirectories))
            {
                var generated = false;
                foreach (var part in Path.GetRelativePath(sourceRoot, file).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
                {
                    generated |= part is "obj" or "bin";
                }

                if (!generated)
                {
                    files.Add(Path.GetFullPath(file), []);
                }
            }

            if (files.Count == 0)
            {
                throw new InvalidOperationException("No production C# source files found under src.");
            }

            var executable = CollectExecutableSources(sourceRoot, comparison);
            foreach (var path in executable)
            {
                _ = files.TryAdd(path, []);
            }

            foreach (var report in reports)
            {
                ReadReport(root, report, files, comparison);
            }

            ReportCoverage(root, files, executable);
        }

        /// <summary>Identifies documents with user code using compiler sequence points from the tested build.</summary>
        /// <param name="sourceRoot">Directory containing production projects.</param>
        /// <param name="comparison">Source path equality.</param>
        /// <returns>Documents with at least one non-hidden instruction range.</returns>
        /// <exception cref="InvalidOperationException">The assembly or its embedded debug information is unavailable.</exception>
        private static HashSet<string> CollectExecutableSources(string sourceRoot, StringComparer comparison)
        {
            var sources = new HashSet<string>(comparison);
            foreach (var project in Directory.EnumerateFiles(sourceRoot, "*.csproj", SearchOption.AllDirectories))
            {
                var name = Path.GetFileNameWithoutExtension(project);
                var output = Path.Combine(Path.GetDirectoryName(project)!, "bin", "Release");
                var prior = sources.Count;
                foreach (var directory in Directory.EnumerateDirectories(output, "net*"))
                {
                    var assembly = Path.Combine(directory, $"{name}.dll");
                    if (!File.Exists(assembly))
                    {
                        continue;
                    }

                    using var binary = File.OpenRead(assembly);
                    using var reader = new PEReader(binary);
                    foreach (var entry in reader.ReadDebugDirectory())
                    {
                        if (entry.Type != DebugDirectoryEntryType.EmbeddedPortablePdb)
                        {
                            continue;
                        }

                        using var symbols = reader.ReadEmbeddedPortablePdbDebugDirectoryData(entry);
                        CollectDocuments(symbols.GetMetadataReader(), sources);
                    }
                }

                if (prior == sources.Count)
                {
                    throw new InvalidOperationException($"No executable source metadata found for {name}.");
                }
            }

            return sources;
        }

        /// <summary>Collects original paths for all visible sequence points.</summary>
        /// <param name="metadata">Embedded portable PDB.</param>
        /// <param name="sources">Documents across production projects.</param>
        private static void CollectDocuments(MetadataReader metadata, HashSet<string> sources)
        {
            foreach (var method in metadata.MethodDebugInformation)
            {
                var information = metadata.GetMethodDebugInformation(method);
                foreach (var point in information.GetSequencePoints())
                {
                    if (point.IsHidden)
                    {
                        continue;
                    }

                    var handle = point.Document.IsNil ? information.Document : point.Document;
                    var document = metadata.GetDocument(handle);
                    _ = sources.Add(Path.GetFullPath(metadata.GetString(document.Name)));
                }
            }
        }

        /// <summary>Reads a Cobertura report.</summary>
        /// <param name="root">The repository root.</param>
        /// <param name="report">The report path.</param>
        /// <param name="files">The source inventory and accumulated coverage.</param>
        /// <param name="comparison">The source path comparer.</param>
        /// <exception cref="InvalidOperationException">Thrown when <c>document.Root?.Name.LocalName != "coverage"</c>.</exception>
        private static void ReadReport(string root, string report, Dictionary<string, Dictionary<int, (bool Hit, int Covered, int Total)>> files, StringComparer comparison)
        {
            var document = XDocument.Load(report);
            if (document.Root?.Name.LocalName != "coverage")
            {
                throw new InvalidOperationException($"Not a Cobertura coverage report: {report}");
            }

            var sources = new List<string> { root };
            foreach (var source in document.Descendants("source"))
            {
                sources.Add(Path.GetFullPath(source.Value, root));
            }

            foreach (var item in document.Descendants("class"))
            {
                var filename = (string?)item.Attribute("filename") ?? throw new InvalidOperationException($"Missing class filename in {report}.");
                var match = FindSource(filename, report, sources, files, comparison);

                if (match is not null)
                {
                    ReadLines(item, files[match], filename, report);
                }
            }
        }

        /// <summary>Resolves a coverage path against the production source inventory.</summary>
        /// <param name="filename">The reported filename.</param>
        /// <param name="report">The report path.</param>
        /// <param name="sources">The reported source roots.</param>
        /// <param name="files">The production source inventory.</param>
        /// <param name="comparison">The source path comparer.</param>
        /// <returns>The matching source path, if any.</returns>
        /// <exception cref="InvalidOperationException">Thrown when <c>match is not null &amp;&amp; !comparison.Equals(match, candidate)</c>.</exception>
        private static string? FindSource(
            string filename,
            string report,
            IEnumerable<string> sources,
            Dictionary<string, Dictionary<int, (bool Hit, int Covered, int Total)>> files,
            StringComparer comparison)
        {
            string? match = null;
            foreach (var source in sources)
            {
                var candidate = Path.GetFullPath(filename.Replace('/', Path.DirectorySeparatorChar), source);
                if (!files.ContainsKey(candidate))
                {
                    continue;
                }

                if (match is not null && !comparison.Equals(match, candidate))
                {
                    throw new InvalidOperationException($"Ambiguous coverage source {filename} in {report}.");
                }

                match = candidate;
            }

            return match;
        }

        /// <summary>Combines line coverage from a single class.</summary>
        /// <param name="item">The class element.</param>
        /// <param name="lines">The accumulated coverage by line.</param>
        /// <param name="filename">The reported filename.</param>
        /// <param name="report">The report path.</param>
        /// <exception cref="InvalidOperationException">Thrown when <c>line.Total != 0 &amp;&amp; line.Total != total</c>.</exception>
        private static void ReadLines(XElement item, Dictionary<int, (bool Hit, int Covered, int Total)> lines, string filename, string report)
        {
            foreach (var element in item.Element(nameof(lines))?.Elements("line") ?? [])
            {
                var number = RequiredInt(element, "number", report);
                var hits = RequiredInt(element, "hits", report);
                ref var line = ref CollectionsMarshal.GetValueRefOrAddDefault(lines, number, out _);
                line.Hit |= hits > 0;
                if (!string.Equals((string?)element.Attribute("branch"), "true", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var (covered, total) = ReadBranches(element, filename, number, report);
                if (line.Total != 0 && line.Total != total)
                {
                    throw new InvalidOperationException($"Inconsistent branch totals for {filename}:{number}.");
                }

                line.Total = total;
                line.Covered = Math.Max(line.Covered, covered);
            }
        }

        /// <summary>Parses a Cobertura branch count.</summary>
        /// <param name="element">The line element.</param>
        /// <param name="filename">The reported filename.</param>
        /// <param name="number">The source line number.</param>
        /// <param name="report">The report path.</param>
        /// <returns>The covered and total branch counts.</returns>
        /// <exception cref="InvalidOperationException">The branch count is invalid.</exception>
        private static (int Covered, int Total) ReadBranches(XElement element, string filename, int number, string report)
        {
            var text = (string?)element.Attribute("condition-coverage") ?? string.Empty;
            var open = text.IndexOf('(');
            var slash = text.IndexOf('/');
            var close = text.IndexOf(')');
            if (open < 0 || slash <= open || close <= slash
                || !int.TryParse(text.AsSpan(open + 1, slash - open - 1), NumberStyles.None, CultureInfo.InvariantCulture, out var covered)
                || !int.TryParse(text.AsSpan(slash + 1, close - slash - 1), NumberStyles.None, CultureInfo.InvariantCulture, out var total)
                || total <= 0 || covered < 0 || covered > total)
            {
                throw new InvalidOperationException($"Invalid branch coverage for {filename}:{number} in {report}.");
            }

            return (covered, total);
        }

        /// <summary>Reports any incomplete coverage.</summary>
        /// <param name="root">The repository root.</param>
        /// <param name="files">The source inventory and accumulated coverage.</param>
        /// <param name="executable">Documents containing executable code according to the compiler.</param>
        /// <exception cref="InvalidOperationException">Thrown when <c>failures != 0</c>.</exception>
        private static void ReportCoverage(string root, Dictionary<string, Dictionary<int, (bool Hit, int Covered, int Total)>> files, HashSet<string> executable)
        {
            var failures = 0;
            foreach (var (file, lines) in files)
            {
                var relative = Path.GetRelativePath(root, file);
                if (lines.Count == 0 && executable.Contains(file))
                {
                    Log($"Missing production source in coverage: {relative}", true);
                    failures++;
                }

                foreach (var (number, line) in lines)
                {
                    if (line.Hit && line.Covered == line.Total)
                    {
                        continue;
                    }

                    Log($"{relative}:{number}: {(line.Hit ? "covered" : "MISSED")} line; branches {line.Covered}/{line.Total}", true);
                    failures++;
                }
            }

            if (failures != 0)
            {
                throw new InvalidOperationException($"Coverage verification failed ({failures} missing files or incomplete lines). "
                    + "Branch totals are conservatively merged because Cobertura does not identify individual branches.");
            }

            Log($"Verified 100% line and branch coverage for {files.Count} production source files.");
        }

        /// <summary>Parses a required nonnegative integer.</summary>
        /// <param name="element">The containing XML element.</param>
        /// <param name="attribute">The required attribute name.</param>
        /// <param name="report">The report path.</param>
        /// <returns>The parsed integer.</returns>
        /// <exception cref="InvalidOperationException">The attribute is missing or invalid.</exception>
        private static int RequiredInt(XElement element, string attribute, string report) =>
            int.TryParse((string?)element.Attribute(attribute), NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value >= 0
                ? value
                : throw new InvalidOperationException($"Invalid {attribute} in {report}.");
    }
}
