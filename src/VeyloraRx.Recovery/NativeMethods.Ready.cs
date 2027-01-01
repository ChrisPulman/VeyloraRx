// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Microsoft.Win32.SafeHandles;

namespace VeyloraRx.Recovery;

/// <summary>Waits for guard readiness and recovery signals using the original kernel handles.</summary>
internal static partial class NativeMethods
{
    /// <summary>Waits until the guard is ready or any recovery condition interrupts startup.</summary>
    /// <param name="guard">The exact guard process handle.</param>
    /// <param name="release">The guard revocation event.</param>
    /// <param name="ready">The guard readiness event.</param>
    /// <param name="revealRequest">An optional independent request to reveal Windows.</param>
    /// <param name="milliseconds">Maximum wait in milliseconds.</param>
    /// <returns>True only when readiness wins the wait.</returns>
    internal static unsafe bool WaitForGuardReady(
        SafeProcessHandle guard,
        EventWaitHandle release,
        EventWaitHandle ready,
        WaitHandle? revealRequest,
        uint milliseconds)
    {
        const uint Capacity = 4;
        SafeHandleMarshaller<SafeProcessHandle>.ManagedToUnmanagedIn process = default;
        SafeHandleMarshaller<SafeWaitHandle>.ManagedToUnmanagedIn revoked = default;
        SafeHandleMarshaller<SafeWaitHandle>.ManagedToUnmanagedIn reveal = default;
        SafeHandleMarshaller<SafeWaitHandle>.ManagedToUnmanagedIn prepared = default;
        try
        {
            process.FromManaged(guard);
            revoked.FromManaged(release.SafeWaitHandle);
            prepared.FromManaged(ready.SafeWaitHandle);
            nint* handles = stackalloc nint[(int)Capacity];
            uint count = 0;
            handles[count] = process.ToUnmanaged();
            count++;
            handles[count] = revoked.ToUnmanaged();
            count++;
            if (revealRequest is not null)
            {
                reveal.FromManaged(revealRequest.SafeWaitHandle);
                handles[count] = reveal.ToUnmanaged();
                count++;
            }

            var readyIndex = count;
            handles[count] = prepared.ToUnmanaged();
            count++;
            return WaitForMultipleObjects(count, handles, 0, milliseconds) == readyIndex;
        }
        finally
        {
            prepared.Free();
            reveal.Free();
            revoked.Free();
            process.Free();
        }
    }

    /// <summary>Waits for the first signaled borrowed kernel handle.</summary>
    /// <param name="count">Number of entries in the handle array.</param>
    /// <param name="handles">Borrowed wait handles in priority order.</param>
    /// <param name="waitAll">Zero to return on the first signal.</param>
    /// <param name="milliseconds">Maximum wait in milliseconds.</param>
    /// <returns>Signaled index, timeout or failure status.</returns>
    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static unsafe partial uint WaitForMultipleObjects(uint count, nint* handles, int waitAll, uint milliseconds);
}
