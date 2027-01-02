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

    /// <summary>Validates failure containment on both unmanaged callback slots.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task CallbackFailuresStayInsideComBoundary()
    {
        var (query, feedback) = FailedCallbacks();
        var failure = new OperationCanceledException().HResult;
        await Assert.That(query).IsEqualTo(failure);
        await Assert.That(feedback).IsEqualTo(failure);
    }

    /// <summary>Checks button state and sticky cancellation without using the live cursor.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task SourceDisposition()
    {
        const int Cancel = 0x40101;
        const uint ModifiedLeft = 0xD;
        var source = new FileDragSource(null);
        await Assert.That(source.QueryContinueDrag(0, ModifiedLeft)).IsEqualTo(0);
        const int Repetitions = 4096;
        var before = GC.GetAllocatedBytesForCurrentThread();
        var disposition = 0;
        for (var i = 0; i < Repetitions; i++)
        {
            disposition |= source.QueryContinueDrag(0, ModifiedLeft);
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        await Assert.That(allocated).IsEqualTo(0L);
        await Assert.That(disposition).IsEqualTo(0);
        await Assert.That(source.QueryContinueDrag(1, ModifiedLeft)).IsEqualTo(Cancel);
        await Assert.That(source.QueryContinueDrag(0, 0)).IsEqualTo(Cancel);
    }

    /// <summary>Requires the initiating button and latches cancellation across recovery resets.</summary>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    public async Task RightButtonDisposition()
    {
        const int Cancel = 0x40101;
        const int Drop = 0x40100;
        const uint Right = 2;
        const uint Both = 3;
        using var reveal = new ManualResetEvent(false);
        var source = new FileDragSource(reveal, true);
        await Assert.That(source.QueryContinueDrag(0, Right)).IsZero();
        await Assert.That(source.QueryContinueDrag(0, 0)).IsEqualTo(Drop);
        source = new(reveal, true);
        await Assert.That(source.QueryContinueDrag(0, Both)).IsEqualTo(Cancel);
        await Assert.That(source.QueryContinueDrag(0, 0)).IsEqualTo(Cancel);
        source = new(reveal, true);
        _ = reveal.Set();
        await Assert.That(source.QueryContinueDrag(0, Right)).IsEqualTo(Cancel);
        _ = reveal.Reset();
        await Assert.That(source.QueryContinueDrag(0, 0)).IsEqualTo(Cancel);
        await Assert.That(new FileDragSource(null).QueryContinueDrag(0, Right)).IsEqualTo(Cancel);
    }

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
                    FileDrag.Start(paths, false, new(null), Read),
                    FileDrag.Start([paths[0]], false, new(null), Read),
                    FileDrag.Start([], false, new(null)),
                    FileDrag.Start(paths, false, new(null), Cancel),
                    FileDrag.Start(paths, false, new(null), static (nint _, nint _, nint _, uint _, out uint effect) =>
                    {
                        effect = 0;
                        return 0x40100;
                    }),
                    FileDrag.Start(paths, true, new(null), Read),
                    FileDrag.Start(["relative.txt"], false, new(null), Read),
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

    /// <summary>Accepts only a single operation from the offered effects.</summary>
    /// <param name="right">Whether the target gets both options.</param>
    /// <param name="link">Whether to offer a shortcut alone.</param>
    /// <param name="accepted">Effect returned by the target.</param>
    /// <param name="expected">Expected status for the target response.</param>
    /// <returns>Asynchronous assertions.</returns>
    [Test]
    [Arguments(false, false, 0U, Cancelled)]
    [Arguments(false, false, 2U, Cancelled)]
    [Arguments(false, false, Link, Cancelled)]
    [Arguments(false, false, 5U, Cancelled)]
    [Arguments(false, true, 0U, Cancelled)]
    [Arguments(false, true, 1U, Cancelled)]
    [Arguments(false, true, 2U, Cancelled)]
    [Arguments(false, true, 5U, Cancelled)]
    [Arguments(true, false, 0U, Cancelled)]
    [Arguments(true, false, 1U, "Drop accepted")]
    [Arguments(true, false, 2U, Cancelled)]
    [Arguments(true, false, Link, "Shortcut drop accepted")]
    [Arguments(true, false, 5U, Cancelled)]
    public async Task VerifyEffects(bool right, bool link, uint accepted, string expected)
    {
        var completion = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var worker = new Thread(() =>
        {
            try
            {
                using var apartment = new Windows.ShellApartment();
                var result = FileDrag.Start([@"C:\Test\one.txt"], link, new(null, right), (nint _, nint _, nint _, uint allowed, out uint effect) =>
                {
                    effect = accepted;
                    var offered = (right, link) switch
                    {
                        (true, _) => Link | 1U,
                        (_, true) => Link,
                        _ => 1U,
                    };
                    return allowed == offered ? 0x40100 : -1;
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
        await Assert.That(await completion.Task.WaitAsync(TimeSpan.FromSeconds(DeadlineSeconds))).IsEqualTo(expected);
    }

    /// <summary>Simulates a failing managed source with a native caller.</summary>
    /// <returns>HRESULT values received by Windows.</returns>
    private static unsafe (int Query, int Feedback) FailedCallbacks()
    {
        const int Query = 3;
        const int Feedback = 4;
        var source = ComInterfaceMarshaller<IDropSource>.ConvertToUnmanaged(new CancelSource { Fail = true });
        try
        {
            var table = *(nint**)source;
            var query = (delegate* unmanaged[Stdcall]<void*, int, uint, int>)table[Query];
            var feedback = (delegate* unmanaged[Stdcall]<void*, uint, int>)table[Feedback];
            return (query(source, 0, 1), feedback(source, 1));
        }
        finally
        {
            ComInterfaceMarshaller<IDropSource>.Free(source);
        }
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
        const int Query = 3;
        const int Feedback = 4;
        var table = *(nint**)source;
        var query = (delegate* unmanaged[Stdcall]<nint, int, uint, int>)table[Query];
        var feedback = (delegate* unmanaged[Stdcall]<nint, uint, int>)table[Feedback];
        if (query(source, 0, 1) != 0 || feedback(source, allowed) != 0x40102 || query(source, 0, 0) != 0x40100
            || allowed is not (1 or Link) || get(data, &format, medium) != 0)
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
