// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;

const string ArchiveName = "VeyloraRx-win-x64.zip";

const string Desktop = "VeyloraRx.exe";

const string Client = "VeyloraRxCtl.exe";

const int RequiredArguments = 2;

const int WithOutputFolder = 3;

var error = Console.Error;

if (args.Length is not (RequiredArguments or WithOutputFolder) || !File.Exists("VeyloraRx.slnx"))
{
    error.WriteLine("From the repository root run dotnet run tools/Package.cs -- <desktop publish folder> <client publish folder> [new output folder]");
    return 1;
}

var folder = args.Length == WithOutputFolder ? args[RequiredArguments] : "artifacts";

var archivePath = Path.Combine(folder, ArchiveName);

var pending = $"{archivePath}.{Guid.NewGuid():N}.tmp";

try
{
    var files = new SortedDictionary<string, string>(StringComparer.Ordinal)
    {
        [Desktop] = CheckPublish(args[0], Desktop),
        [Client] = CheckPublish(args[1], Client),
        ["README.md"] = "README.md",
        ["DESIGN.md"] = "DESIGN.md",
        ["LICENSE"] = "LICENSE",
    };
    AddResources(files, "docs", [".md", ".png"]);
    AddResources(files, "branding", [".md", ".svg", ".ico", ".png"]);
    _ = Directory.CreateDirectory(folder);
    WriteArchive(pending, files);
    VerifyArchive(pending, files);
    File.Move(pending, archivePath, overwrite: args.Length == RequiredArguments);
    using var published = File.OpenRead(archivePath);
    var output = Console.Out;
    output.WriteLine($"Verified {files.Count} files in {archivePath}");
    output.WriteLine($"SHA-256 {Convert.ToHexString(SHA256.HashData(published))}");
    return 0;
}
catch (Exception exception)
{
    error.WriteLine(exception.Message);
    return 1;
}
finally
{
    File.Delete(pending);
}

static string CheckPublish(string folder, string name)
{
    var path = Path.Combine(folder, name);
    var symbols = Path.ChangeExtension(path, ".pdb");
    foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
    {
        if (!file.Equals(path, StringComparison.OrdinalIgnoreCase) && !file.Equals(symbols, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"Unexpected publish file {file}");
        }
    }

    using var stream = File.OpenRead(path);
    using var reader = new PEReader(stream);
    if (reader.PEHeaders.CoffHeader.Machine != Machine.Amd64 || reader.PEHeaders.CorHeader is not null || !reader.PEHeaders.IsExe)
    {
        throw new InvalidDataException($"Expected a native Windows x64 executable at {path}");
    }

    return path;
}

static void AddResources(SortedDictionary<string, string> files, string folder, ReadOnlySpan<string> extensions)
{
    foreach (var file in Directory.EnumerateFiles(folder))
    {
        if (extensions.Contains(Path.GetExtension(file)))
        {
            files.Add($"{folder}/{Path.GetFileName(file)}", file);
        }
    }
}

static void WriteArchive(string path, SortedDictionary<string, string> files)
{
    const int Year = 2000;
    var timestamp = new DateTimeOffset(Year, 1, 1, 0, 0, 0, TimeSpan.Zero);
    using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
    using var archive = new ZipArchive(stream, ZipArchiveMode.Create);
    foreach (var (name, file) in files)
    {
        var entry = archive.CreateEntry(name, CompressionLevel.Optimal);
        entry.LastWriteTime = timestamp;
        using var input = File.OpenRead(file);
        using var target = entry.Open();
        input.CopyTo(target);
    }
}

static void VerifyArchive(string path, SortedDictionary<string, string> files)
{
    using var archive = ZipFile.OpenRead(path);
    if (archive.Entries.Count != files.Count)
    {
        throw new InvalidDataException("Unexpected archive entry count.");
    }

    foreach (var (name, file) in files)
    {
        using var original = File.OpenRead(file);
        using var packed = archive.GetEntry(name)?.Open() ?? throw new InvalidDataException($"Missing {name}");
        if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(original), SHA256.HashData(packed)))
        {
            throw new InvalidDataException($"Archive mismatch for {name}");
        }
    }
}
