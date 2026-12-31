// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Tests;

/// <summary>Verifies sync root discovery with synthetic metadata only.</summary>
public sealed class OneDriveFoldersTests
{
    /// <summary>Personal account key.</summary>
    private const string Personal = "Personal";

    /// <summary>Generic fallback name.</summary>
    private const string Generic = "OneDrive";

    /// <summary>First synthetic work root.</summary>
    private const string BusinessA = @"C:\Sync\BusinessA";

    /// <summary>Combines accounts, environment fallbacks and additional sync mounts.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task OrdersAndDeduplicatesRoots()
    {
        const int ExpectedRoots = 5;
        var environment = new Dictionary<string, string> { ["OneDriveConsumer"] = @"C:\Sync\Personal\", ["OneDriveCommercial"] = @"C:\Sync\BusinessB", [Generic] = @"c:\sync\businessb" };
        static string[] Children(string key) => key == OneDriveFolders.AccountsKey ? ["Business2", Personal, "Business1"] : ["Library", "Duplicate"];
        static string? Value(string key, string _) => key switch
        {
            OneDriveFolders.AccountsKey + @"\Personal" => @"c:\sync\personal",
            OneDriveFolders.AccountsKey + @"\Business1" or OneDriveFolders.ProvidersKey + @"\Duplicate" => BusinessA,
            OneDriveFolders.AccountsKey + @"\Business2" => @"C:\Sync\BusinessB",
            OneDriveFolders.ProvidersKey + @"\Library" => @"C:\Sync\Library",
            _ => @"C:\Sync\OtherLibrary",
        };
        var tiles = OneDriveFolders.Discover(name => environment.GetValueOrDefault(name), Children, Value, static _ => true);
        await Assert.That(tiles.Length).IsEqualTo(ExpectedRoots);
        await Assert.That(tiles[0].Title).IsEqualTo(Personal);
        await Assert.That(tiles[1].Title).IsEqualTo("BusinessA");
        await Assert.That(tiles[2].Title).IsEqualTo("BusinessB");
        await Assert.That(tiles[3].Title).IsEqualTo("Library");
        await Assert.That(tiles[4].Title).IsEqualTo("OtherLibrary");
        await Assert.That(tiles[0].Target).IsEqualTo(@"C:\Sync\Personal");
        await Assert.That(tiles[1].Target).IsEqualTo(BusinessA);
        await Assert.That(Array.TrueForAll(tiles, static tile => tile.Verb == "browse")).IsTrue();
    }

    /// <summary>Rejects malformed, remote and unavailable directories before presentation.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task RejectsInvalidRoots()
    {
        string[] invalid = [string.Empty, " ", "a", @"1:\x", "C:x", "C:|x", @"\\server\share", @"\\?\C:\x", "C:\\bad\0path", @"C:\missing"];
        foreach (var path in invalid)
        {
            var tiles = OneDriveFolders.Discover(_ => path, static _ => [], static (_, _) => null, static _ => false);
            await Assert.That(tiles.Length).IsEqualTo(0);
        }

        var root = OneDriveFolders.Discover(static name => name == Generic ? "C:/" : null, static _ => [], static (_, _) => null, static _ => true);
        await Assert.That(root[0].Target).IsEqualTo(@"C:\");
        await Assert.That(root[0].Title).IsEqualTo(@"C:\");
    }

    /// <summary>Resolves optional accounts without guessing a user, tenant or default directory.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task UsesOnlyRegisteredNames()
    {
        var none = OneDriveFolders.Discover(static _ => null, static _ => [], static (_, _) => null, static _ => true);
        await Assert.That(none.Length).IsEqualTo(0);
        const string Custom = @"E:\Storage\Équipe – Nord";
        var single = OneDriveFolders.Discover(static name => name == Generic ? Custom : null, static _ => [], static (_, _) => null, static _ => true);
        await Assert.That(single.Length).IsEqualTo(1);
        await Assert.That(single[0].Title).IsEqualTo("Équipe – Nord");
        await Assert.That(single[0].Target).IsEqualTo(Custom);
        const int LibraryCount = 2;
        var twins = OneDriveFolders.Discover(
            static _ => null,
            static key => key == OneDriveFolders.ProvidersKey ? ["East", "West"] : [],
            static (key, _) => key switch
            {
                OneDriveFolders.ProvidersKey + @"\East" => @"D:\East\Shared",
                OneDriveFolders.ProvidersKey + @"\West" => @"D:\West\Shared",
                _ => null,
            },
            static _ => true);
        await Assert.That(twins.Length).IsEqualTo(LibraryCount);
        await Assert.That(twins[0].Title).IsEqualTo("Shared");
        await Assert.That(twins[1].Title).IsEqualTo(@"Shared (D:\West)");
        await Assert.That(twins[1].Target).IsEqualTo(@"D:\West\Shared");
    }

    /// <summary>One failing source leaves other registrations available.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task IsolatesUnavailableMetadata()
    {
        var tiles = OneDriveFolders.Discover(
            static _ => throw new System.Security.SecurityException(),
            static key => key == OneDriveFolders.AccountsKey ? [Personal] : throw new IOException(),
            static (_, _) => @"C:\Sync\Personal",
            static _ => true);
        await Assert.That(tiles.Length).IsEqualTo(1);
        var unavailable = OneDriveFolders.Discover(
            static _ => @"C:\Sync",
            static _ => throw new UnauthorizedAccessException(),
            static (_, _) => throw new NotSupportedException(),
            static _ => throw new ArgumentException());
        await Assert.That(unavailable.Length).IsEqualTo(0);
        await Assert.That(OneDriveFolders.Safe(static () => 1, 0)).IsEqualTo(1);
        await Assert.That(static () => OneDriveFolders.Safe(static () => throw new InvalidOperationException(), 0)).Throws<InvalidOperationException>();
    }

    /// <summary>Reads only known harmless Windows metadata for adapter smoke coverage.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task ReadsRegistryMetadata()
    {
        const string AbsentKey = @"Software\VeyloraRx.Tests\UnregisteredOneDriveFixture";
        await Assert.That(OneDriveFolders.SubKeys(AbsentKey).Length).IsEqualTo(0);
        await Assert.That(OneDriveFolders.Value(AbsentKey, "MountPoint")).IsNull();
        await Assert.That(OneDriveFolders.SubKeys(@"Software\Microsoft").Length > 0).IsTrue();
        await Assert.That(OneDriveFolders.Value(@"Software\Microsoft", "VeyloraRxMissingFixtureValue")).IsNull();
        await Assert.That(Array.TrueForAll(OneDriveFolders.Discover(), static tile => Path.IsPathFullyQualified(tile.Target))).IsTrue();
    }
}
