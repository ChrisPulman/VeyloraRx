// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx.Windows.Tests;

/// <summary>Verifies ownership and stale window handling.</summary>
public sealed partial class ApplicationIconTests
{
    /// <summary>Small test icon.</summary>
    private const int SmallPixels = 16;

    /// <summary>Large test icon.</summary>
    private const int LargePixels = 48;

    /// <summary>Invalid dimension.</summary>
    private const int TooLarge = 257;

    /// <summary>Large class selector.</summary>
    private const int LargeClass = -14;

    /// <summary>Fake copied handle.</summary>
    private const int CopiedHandle = 2;

    /// <summary>Fake file handle.</summary>
    private const int FileHandle = 3;

    /// <summary>Continues to display a folder if the shell image list is unavailable.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task MissingShellImageList()
    {
        var api = new ApplicationIconApi();
        using var icon = new ApplicationIcon(ApplicationIconApi.FolderOrFallback(0, LargePixels), api.Release);
        await Assert.That(icon.IsInvalid).IsFalse();
        await Assert.That(ApplicationIconApi.FolderOrFallback(CopiedHandle, LargePixels)).IsEqualTo((nint)CopiedHandle);
    }

    /// <summary>Retains registered application icons and falls back to an owned document icon if no association is available.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task MissingTypeIcon()
    {
        var api = new ApplicationIconApi();
        using var icon = new ApplicationIcon(ApplicationIconApi.FileOrFallback(0, SmallPixels), api.Release);
        await Assert.That(icon.IsInvalid).IsFalse();
        await Assert.That(ApplicationIconApi.FileOrFallback(CopiedHandle, LargePixels)).IsEqualTo((nint)CopiedHandle);
    }

    /// <summary>Checks a dotted folder and an extensionless file on the native path.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task DottedFolderAndExtensionlessFile()
    {
        var root = Directory.CreateTempSubdirectory("VeyloraRx.icons-");
        try
        {
            var path = Path.Combine(root.FullName, "LICENSE");
            await File.WriteAllTextAsync(path, string.Empty);
            var source = new ApplicationIconSource();
            using var folder = source.Load(null, root.FullName, LargePixels);
            using var file = source.Load(null, path, SmallPixels);
            await Assert.That(folder).IsNotNull();
            await Assert.That(file).IsNotNull();
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Requests the installed Device Manager resource and leaves ownership with the icon wrapper.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task ConsoleIcon()
    {
        var path = Path.Combine(Environment.SystemDirectory, "devmgmt.msc");
        using var icon = new ApplicationIconSource().Load(null, path, LargePixels);
        await Assert.That(icon).IsNotNull();
    }

    /// <summary>Checks only registered folder identifiers reach the Windows shell icon provider.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task RegisteredFolderIcon()
    {
        const string Computer = "shell:MyComputerFolder";
        var api = new ApplicationIconApi { ShellFolders = new Dictionary<string, string>(StringComparer.Ordinal) { ["this-pc"] = Computer } };
        var source = new ApplicationIconSource(api);
        using var icon = source.Load(null, "this-pc", SmallPixels);
        await Assert.That(icon).IsNotNull();
        await Assert.That(source.Load(null, Computer, SmallPixels)).IsNull();
    }

    /// <summary>Checks every acquisition outcome with deterministic boundaries.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task AcquiresAndReleasesOwnedCopies()
    {
        var window = new WindowItem(1, 1, "test", "test", "test", false, false);
        var api = new FakeIconApi();
        var source = new ApplicationIconSource(api);
        await Assert.That(source.Load(null, string.Empty, 0)).IsNull();
        await Assert.That(source.Load(null, string.Empty, TooLarge)).IsNull();
        using (var invalid = new ApplicationIcon(0, api.Release))
        {
            await Assert.That(invalid.IsInvalid).IsTrue();
        }

        using (var icon = source.Load(window, string.Empty, SmallPixels))
        {
            await Assert.That(icon).IsNotNull();
            await Assert.That(icon!.IsInvalid).IsFalse();
        }

        await Assert.That(api.Releases).IsEqualTo(1);
        api.Current = false;
        api.File = FileHandle;
        using (var icon = source.Load(window, string.Empty, LargePixels))
        {
            await Assert.That(icon!.IsInvalid).IsFalse();
        }

        api.Current = true;
        api.Borrowed = 0;
        api.File = 0;
        await Assert.That(source.Load(window, string.Empty, LargePixels)).IsNull();
        api.Borrowed = 1;
        api.Copied = 0;
        await Assert.That(source.Load(window, string.Empty, SmallPixels)).IsNull();
        api.Copied = CopiedHandle;
        api.RemainingChecks = 1;
        await Assert.That(source.Load(window, string.Empty, SmallPixels)).IsNull();
        api.RemainingChecks = CopiedHandle;
        await Assert.That(source.Load(window, string.Empty, SmallPixels)).IsNull();
        await Assert.That(api.Releases).IsEqualTo(FileHandle);
        await Assert.That(ApplicationIconApi.OwnExtracted(0, 1, api.Release)).IsEqualTo((nint)0);
        await Assert.That(ApplicationIconApi.OwnExtracted(1, 0, api.Release)).IsEqualTo((nint)0);
        api.RemainingChecks = int.MaxValue;
        api.Borrowed = 0;
        api.Class = 1;
        using var classIcon = source.Load(window, string.Empty, LargePixels);
        await Assert.That(classIcon).IsNotNull();
    }

    /// <summary>Checks native local resource lookup without desktop interaction.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ReadsOnlyLocalResources()
    {
        var api = new ApplicationIconApi();
        var source = new ApplicationIconSource();
        await Assert.That(source.Load(null, @"\\server\share\app.exe", SmallPixels)).IsNull();
        foreach (var path in new[] { string.Empty, "x", "1:\\x", "C:x", "C:/x", @"C:\x:stream", @"\\?\C:\x", @"Z:\missing", @"C:\missing-resource" })
        {
            await Assert.That(ApplicationIconApi.IsLocalPath(path)).IsFalse();
        }

        await Assert.That(api.IsCurrent(new(0, 0, string.Empty, string.Empty, string.Empty, false, false))).IsFalse();
        await Assert.That(api.WindowIcon(0, 0)).IsEqualTo((nint)0);
        await Assert.That(ProbeOwnedWindow(api)).IsTrue();
        await Assert.That(api.ClassIcon(0, LargeClass)).IsEqualTo((nint)0);
        await Assert.That(api.Copy(0, SmallPixels)).IsEqualTo((nint)0);
        await Assert.That(api.Release(0)).IsFalse();
        var library = Path.Combine(Environment.SystemDirectory, "shell32.dll");
        using var icon = source.Load(null, library, LargePixels);
        await Assert.That(icon).IsNotNull();
        await Assert.That(CopyOwned(library, api)).IsTrue();
        using var folder = source.Load(null, Environment.SystemDirectory, SmallPixels);
        await Assert.That(folder).IsNotNull();
        var pathName = Path.Combine(Path.GetTempPath(), $"VeyloraRx-icon-{Guid.NewGuid():N}.exe");
        try
        {
            await File.WriteAllTextAsync(pathName, "invalid image");
            using var fallback = source.Load(null, pathName, LargePixels);
            await Assert.That(fallback).IsNotNull();
            await Assert.That(ApplicationIconApi.Extract(pathName, 0, SmallPixels)).IsEqualTo((nint)0);
        }
        finally
        {
            File.Delete(pathName);
        }

        await Assert.That(ApplicationIconApi.IsResource("file.ico")).IsTrue();
        await Assert.That(ApplicationIconApi.IsResource("file.exe")).IsTrue();
        await Assert.That(ApplicationIconApi.IsResource("file.txt")).IsFalse();
        var directory = Path.Combine(Path.GetTempPath(), $"VeyloraRx-reparse-{Guid.NewGuid():N}");
        _ = Directory.CreateSymbolicLink(directory, Environment.SystemDirectory);
        try
        {
            await Assert.That(ApplicationIconApi.IsLocalPath(Path.Combine(directory, "shell32.dll"))).IsFalse();
        }
        finally
        {
            Directory.Delete(directory);
        }
    }

    /// <summary>Preserves a caller's existing COM apartment.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task PreservesExistingApartment()
    {
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            const uint staMode = 2;
            _ = VeyloraRx.Windows.NativeMethods.CoInitializeEx(0, staMode);
            try
            {
                using var icon = new ApplicationIconSource().Load(null, Environment.SystemDirectory, SmallPixels);
                completion.SetResult(icon is not null);
            }
            catch (Exception error)
            {
                completion.SetException(error);
            }
            finally
            {
                VeyloraRx.Windows.NativeMethods.CoUninitialize();
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        await Assert.That(await completion.Task).IsTrue();
    }

    /// <summary>Copies a handle under a held reference.</summary>
    /// <param name="path">The local resource.</param>
    /// <param name="api">Native calls.</param>
    /// <returns>Whether copying and releasing succeeded.</returns>
    private static bool CopyOwned(string path, ApplicationIconApi api)
    {
        var owned = ApplicationIconApi.Extract(path, 0, SmallPixels);
        try
        {
            var copied = api.Copy(owned, SmallPixels);
            return copied != 0 && api.Release(copied);
        }
        finally
        {
            _ = api.Release(owned);
        }
    }

    /// <summary>Probes only an owned invisible message window.</summary>
    /// <param name="api">The native boundary.</param>
    /// <returns>Whether the bounded message completed.</returns>
    private static unsafe bool ProbeOwnedWindow(ApplicationIconApi api)
    {
        const int messageParent = -3;
        fixed (char* className = "STATIC")
        {
            var window = NativeMethods.CreateWindowExW(0, className, null, 0, 0, 0, 0, 0, messageParent, 0, 0, 0);
            try
            {
                return window != 0 && api.WindowIcon(window, 0) == 0;
            }
            finally
            {
                _ = NativeMethods.DestroyWindow(window);
            }
        }
    }

    /// <summary>Creates and destroys test-owned resources.</summary>
    private static unsafe partial class NativeMethods
    {
        /// <summary>Creates an invisible message-only window.</summary>
        /// <param name="extended">Extended style.</param>
        /// <param name="className">System class.</param>
        /// <param name="title">Unused title.</param>
        /// <param name="style">Style.</param>
        /// <param name="x">Unused horizontal coordinate.</param>
        /// <param name="y">Unused vertical coordinate.</param>
        /// <param name="width">Unused width.</param>
        /// <param name="height">Unused height.</param>
        /// <param name="parent">Message-only parent.</param>
        /// <param name="menu">Unused menu.</param>
        /// <param name="instance">Unused instance.</param>
        /// <param name="parameter">Unused parameter.</param>
        /// <returns>Owned window handle.</returns>
        [System.Runtime.InteropServices.DefaultDllImportSearchPaths(System.Runtime.InteropServices.DllImportSearchPath.System32)]
        [System.Runtime.InteropServices.LibraryImport("user32.dll")]
        internal static partial nint CreateWindowExW(
            uint extended,
            char* className,
            char* title,
            uint style,
            int x,
            int y,
            int width,
            int height,
            nint parent,
            nint menu,
            nint instance,
            nint parameter);

        /// <summary>Destroys the test window.</summary>
        /// <param name="window">Owned window.</param>
        /// <returns>Success status.</returns>
        [System.Runtime.InteropServices.DefaultDllImportSearchPaths(System.Runtime.InteropServices.DllImportSearchPath.System32)]
        [System.Runtime.InteropServices.LibraryImport("user32.dll")]
        internal static partial int DestroyWindow(nint window);
    }
}
