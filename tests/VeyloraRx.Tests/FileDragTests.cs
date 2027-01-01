// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Runtime.InteropServices.Marshalling;
using VeyloraRx.Clipboard;

namespace VeyloraRx.Tests;

/// <summary>Reads the real shell data object without entering an interactive drag loop.</summary>
public sealed partial class FileDragTests
{
    /// <summary>Windows shortcut effect.</summary>
    private const uint Link = 4;

    /// <summary>Feedback when no permitted drop is confirmed.</summary>
    private const string Cancelled = "Drag cancelled";

    /// <summary>Checks the Windows payload and result on an isolated apartment.</summary>
    /// <param name="sta">Whether OLE may initialize.</param>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task DataObject(bool sta)
    {
        const string Failed = "Cannot drag this selection. Try Windows Explorer.";
        var completion = new TaskCompletionSource<string[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        var worker = new Thread(() =>
        {
            try
            {
                using var apartment = new Windows.ShellApartment();
                string[] paths = [@"C:\Test\one.txt", @"C:\Test\folder α"];
                completion.SetResult(
                [
                    FileDrag.Start(paths, false, Read),
                    FileDrag.Start([paths[0]], false, Read),
                    FileDrag.Start([], false),
                    FileDrag.Start(paths, false, Cancel),
                    FileDrag.Start(paths, false, static (nint _, nint _, nint _, uint _, out uint effect) =>
                    {
                        effect = 0;
                        return 0x40100;
                    }),
                    FileDrag.Start(paths, true, Read),
                    FileDrag.Start(["relative.txt"], false, Read),
                ]);
            }
            catch (Exception error)
            {
                completion.SetException(error);
            }
        });
        worker.IsBackground = true;
        worker.SetApartmentState(sta ? ApartmentState.STA : ApartmentState.MTA);
        worker.Start();
        const int DeadlineSeconds = 10;
        var results = await completion.Task.WaitAsync(TimeSpan.FromSeconds(DeadlineSeconds));
        await Assert.That(results[0]).IsEqualTo(sta ? "Drop accepted" : Failed);
        await Assert.That(results[1]).IsEqualTo(sta ? Cancelled : Failed);
        await Assert.That(results[2]).IsEqualTo(Failed);
        await Assert.That(results[3]).IsEqualTo(sta ? Cancelled : Failed);
        await Assert.That(results[4]).IsEqualTo(results[3]);
        await Assert.That(results[5]).IsEqualTo(sta ? "Shortcut drop accepted" : Failed);
        await Assert.That(results[6]).IsEqualTo(Failed);
    }

    /// <summary>Rejects target effects that were not the single effect offered by the source.</summary>
    /// <param name="link">Whether to offer a shortcut.</param>
    /// <param name="accepted">Effect returned by the target.</param>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    [Arguments(false, 0U)]
    [Arguments(false, 2U)]
    [Arguments(false, Link)]
    [Arguments(false, 5U)]
    [Arguments(true, 0U)]
    [Arguments(true, 1U)]
    [Arguments(true, 2U)]
    [Arguments(true, 5U)]
    public async Task RejectUnpermittedEffects(bool link, uint accepted)
    {
        var completion = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var worker = new Thread(() =>
        {
            try
            {
                using var apartment = new Windows.ShellApartment();
                var result = FileDrag.Start([@"C:\Test\one.txt"], link, (nint _, nint _, nint _, uint allowed, out uint effect) =>
                {
                    effect = accepted;
                    return allowed == (link ? Link : 1U) ? 0x40100 : -1;
                });
                completion.SetResult(result);
            }
            catch (Exception error)
            {
                completion.SetException(error);
            }
        });
        worker.IsBackground = true;
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
        const int DeadlineSeconds = 10;
        await Assert.That(await completion.Task.WaitAsync(TimeSpan.FromSeconds(DeadlineSeconds))).IsEqualTo(Cancelled);
    }

    /// <summary>Runs the shell loop with a source that never permits a drop.</summary>
    /// <param name="window">Drag image provider.</param>
    /// <param name="data">Borrowed data object.</param>
    /// <param name="source">Unused default source.</param>
    /// <param name="allowed">Permitted effects.</param>
    /// <param name="effect">Accepted effect.</param>
    /// <returns>Native result.</returns>
    private static unsafe int Cancel(nint window, nint data, nint source, uint allowed, out uint effect)
    {
        var cancel = (nint)ComInterfaceMarshaller<IDropSource>.ConvertToUnmanaged(new CancelSource());
        try
        {
            // Wake the modal loop on this test thread even when no physical mouse is attached.
            const uint KeyDown = 0x100;
            const uint Escape = 0x1B;
            _ = VeyloraRx.NativeMethods.PostMessage(0, KeyDown, Escape, 0);
            return VeyloraRx.NativeMethods.SHDoDragDrop(window, data, cancel, allowed, out effect);
        }
        finally
        {
            ComInterfaceMarshaller<IDropSource>.Free((void*)cancel);
        }
    }

    /// <summary>Emulates a target reading the offered storage medium.</summary>
    /// <param name="window">Source window.</param>
    /// <param name="data">Data object.</param>
    /// <param name="source">Drop source.</param>
    /// <param name="allowed">Allowed effects.</param>
    /// <param name="effect">Accepted effect.</param>
    /// <returns>Simulated drop status.</returns>
    private static unsafe int Read(nint window, nint data, nint source, uint allowed, out uint effect)
    {
        const int GetData = 3;
        const short Files = 15;
        effect = allowed;
        var format = new FORMATETC { cfFormat = Files, dwAspect = DVASPECT.DVASPECT_CONTENT, lindex = -1, tymed = TYMED.TYMED_HGLOBAL };
        var get = (delegate* unmanaged[Stdcall]<nint, FORMATETC*, nint*, int>)(*(nint**)data)[GetData];
        nint* medium = stackalloc nint[3];
        if (allowed is not (1 or Link) || get(data, &format, medium) != 0)
        {
            return -1;
        }

        try
        {
            return ClipboardText.ReadDrop(medium[1]) switch
            {
                [@"C:\Test\one.txt", @"C:\Test\folder α"] => 0x40100,
                [@"C:\Test\one.txt"] => 0x40101,
                _ => -1,
            };
        }
        finally
        {
            NativeMethods.ReleaseStgMedium(medium);
        }
    }

    /// <summary>Native release operations.</summary>
    private static partial class NativeMethods
    {
        /// <summary>Releases storage returned by IDataObject.GetData.</summary>
        /// <param name="medium">Borrowed storage.</param>
        [LibraryImport("ole32.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static unsafe partial void ReleaseStgMedium(nint* medium);
    }
}
