// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using VeyloraRx.Ntfs;

namespace VeyloraRx.Ntfs.Tests;

/// <summary>Exercises NTFS alias discovery without a privileged volume handle.</summary>
public sealed partial class NtfsLinkTests
{
    /// <summary>Checks each native name independently, including a longer second path.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task DiscoversAndFiltersAliases()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var file = Path.Combine(folder.FullName, "original.txt");
            var secondary = folder.CreateSubdirectory("secondary");
            var alias = Path.Combine(secondary.FullName, "other.txt");
            await File.WriteAllTextAsync(file, "fixture", CancellationToken.None);
            await Assert.That(NativeMethods.CreateHardLink(alias, file, 0)).IsNotEqualTo(0);
            var checkedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var visible = new List<string>();
            NtfsLinks.Visit(
                file,
                name =>
                {
                    _ = checkedNames.Add(name.ToString());
                    return name.EndsWith("other.txt", StringComparison.Ordinal);
                },
                name => visible.Add(name.ToString()),
                CancellationToken.None);
            const int DrivePrefix = 2;
            await Assert.That(checkedNames.SetEquals([file[DrivePrefix..], alias[DrivePrefix..]])).IsTrue();
            await Assert.That(visible.Count).IsEqualTo(1);
            await Assert.That(visible[0]).IsEqualTo(alias[DrivePrefix..]);
            var identity = NtfsAccess.Resolve(file[0], file.AsSpan(DrivePrefix));
            await Assert.That(identity.HasValue).IsTrue();
            var expected = identity.GetValueOrDefault();
            await Assert.That(NtfsAccess.Resolve(alias[0], alias.AsSpan(DrivePrefix))).IsEqualTo(identity);
            var verified = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            NtfsAccess.VisitVerified(file, expected, name => _ = verified.Add(name.ToString()), CancellationToken.None);
            await Assert.That(verified.SetEquals(checkedNames)).IsTrue();
            verified.Clear();
            NtfsAccess.VisitVerified(file, (expected.Serial ^ 1, expected.Reference), name => _ = verified.Add(name.ToString()), CancellationToken.None);
            NtfsAccess.VisitVerified(file, (expected.Serial, expected.Reference ^ 1), name => _ = verified.Add(name.ToString()), CancellationToken.None);
            NtfsAccess.VisitVerified($"{file}.missing", expected, name => _ = verified.Add(name.ToString()), CancellationToken.None);
            NtfsAccess.VisitVerified("relative", expected, name => _ = verified.Add(name.ToString()), CancellationToken.None);
            NtfsAccess.VisitVerified(string.Empty, expected, name => _ = verified.Add(name.ToString()), CancellationToken.None);
            await Assert.That(verified.Count).IsEqualTo(0);
            await CheckRestrictedParent(secondary, file, alias, expected);
            using var stop = new CancellationTokenSource();
            await Assert.That(() => NtfsLinks.Visit(alias, static _ => true, _ => stop.Cancel(), stop.Token)).Throws<OperationCanceledException>();
            await Assert.That(() => NtfsLinks.Visit(alias, static _ => true, static _ => { }, stop.Token)).Throws<OperationCanceledException>();
            await Assert.That(() => NtfsLinks.Visit($"{file}.missing", static _ => true, static _ => { }, CancellationToken.None)).Throws<Win32Exception>();
        }
        finally
        {
            folder.Delete(true);
        }
    }

    /// <summary>Rejects partial results and invalid names before committing a generation.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsIncompleteEnumeration()
    {
        const int AccessDenied = 5;
        await Assert.That(static () => NtfsLinks.Drain(1, ['a', '\0'], static (_, _) => AccessDenied, static _ => false, static _ => { }, CancellationToken.None)).Throws<Win32Exception>();
        await Assert.That(static () => NtfsLinks.Drain(1, ['a'], static (_, _) => AccessDenied, static _ => true, static _ => { }, CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>Denies listing one fixture directory while leaving the other alias available.</summary>
    /// <param name="secondary">New test directory containing only the second link.</param>
    /// <param name="file">Accessible source.</param>
    /// <param name="alias">Name below the restricted parent.</param>
    /// <param name="expected">Source identity.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task CheckRestrictedParent(DirectoryInfo secondary, string file, string alias, (uint Serial, ulong Reference) expected)
    {
        const int DrivePrefix = 2;
        var directory = alias[DrivePrefix..(alias.LastIndexOf('\\') + 1)];
        var parent = NtfsAccess.ResolveDirectory(alias[0], directory).GetValueOrDefault();
        (string Name, ulong Reference)[] entries = [(Path.GetFileName(alias), expected.Reference)];
        await Assert.That(NtfsAccess.VerifyBatch(alias[0], directory, parent, entries, CancellationToken.None)).IsEqualTo(1UL);
        using var account = WindowsIdentity.GetCurrent();
        var permissions = secondary.GetAccessControl(AccessControlSections.Access);
        var deny = new FileSystemAccessRule(account.User!, FileSystemRights.ListDirectory, AccessControlType.Deny);
        permissions.AddAccessRule(deny);
        try
        {
            secondary.SetAccessControl(permissions);
            await Assert.That(NtfsAccess.VerifyBatch(alias[0], directory, parent, entries, CancellationToken.None)).IsEqualTo(0UL);
            await Assert.That(NtfsAccess.Revalidate(alias[0], directory, parent, 1)).IsEqualTo(0UL);
            await Assert.That(NtfsAccess.Resolve(alias[0], alias.AsSpan(DrivePrefix))).IsNull();
            var visible = new List<string>();
            NtfsAccess.VisitVerified(file, expected, name => visible.Add(name.ToString()), CancellationToken.None);
            await Assert.That(visible.Count).IsEqualTo(1);
            await Assert.That(visible[0]).IsEqualTo(file[DrivePrefix..]);
        }
        finally
        {
            permissions.RemoveAccessRuleSpecific(deny);
            secondary.SetAccessControl(permissions);
        }

        await Assert.That(NtfsAccess.Resolve(alias[0], alias.AsSpan(DrivePrefix))).IsEqualTo(expected);
        await Assert.That(NtfsAccess.VerifyBatch(alias[0], directory, parent, entries, CancellationToken.None)).IsEqualTo(1UL);
    }

    /// <summary>Creates aliases only in the test's own temporary folder.</summary>
    private static partial class NativeMethods
    {
        /// <summary>Creates one additional link.</summary>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("kernel32.dll", EntryPoint = "CreateHardLinkW", StringMarshalling = StringMarshalling.Utf16)]
        internal static partial int CreateHardLink(string alias, string original, nint security);
    }
}
