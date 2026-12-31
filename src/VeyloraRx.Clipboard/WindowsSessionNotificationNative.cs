// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.InteropServices;

namespace VeyloraRx.Clipboard;

/// <summary>System32 WTS notification bindings without runtime marshaling.</summary>
[DebuggerDisplay("Windows session notification bindings")]
internal sealed unsafe class WindowsSessionNotificationNative : ISessionNotificationNative
{
    /// <summary>The extended session-information class.</summary>
    private const int ExtendedSessionInformation = 25;

    /// <summary>The current session identifier.</summary>
    private const uint CurrentSession = uint.MaxValue;

    /// <summary>The minimum extended header including session flags.</summary>
    private const uint MinimumInformationBytes = 20;

    /// <summary>The connection-state field offset.</summary>
    private const int StateOffset = 12;

    /// <summary>The lock-state field offset.</summary>
    private const int FlagsOffset = 16;

    /// <summary>The process-lifetime WTS module.</summary>
    private static readonly nint Module = NativeLibrary.Load("wtsapi32.dll", typeof(WindowsSessionNotificationNative).Assembly, DllImportSearchPath.System32);

    /// <summary>The registration export.</summary>
    private readonly delegate* unmanaged[Stdcall]<nint, uint, int> _register;

    /// <summary>The unregistration export.</summary>
    private readonly delegate* unmanaged[Stdcall]<nint, int> _unregister;

    /// <summary>The extended session query export.</summary>
    private readonly delegate* unmanaged[Stdcall]<nint, uint, int, out nint, out uint, int> _query;

    /// <summary>The returned buffer release export.</summary>
    private readonly delegate* unmanaged[Stdcall]<nint, void> _free;

    /// <summary>Initializes a new instance of the <see cref="WindowsSessionNotificationNative"/> class.</summary>
    internal WindowsSessionNotificationNative()
        : this(static name => NativeLibrary.GetExport(Module, name))
    {
    }

    /// <summary>Initializes a new instance of the <see cref="WindowsSessionNotificationNative"/> class.</summary>
    /// <param name="resolve">The export resolver.</param>
    internal WindowsSessionNotificationNative(Func<string, nint> resolve)
    {
        _register = (delegate* unmanaged[Stdcall]<nint, uint, int>)resolve("WTSRegisterSessionNotification");
        _unregister = (delegate* unmanaged[Stdcall]<nint, int>)resolve("WTSUnRegisterSessionNotification");
        _query = (delegate* unmanaged[Stdcall]<nint, uint, int, out nint, out uint, int>)resolve("WTSQuerySessionInformationW");
        _free = (delegate* unmanaged[Stdcall]<nint, void>)resolve("WTSFreeMemory");
    }

    /// <inheritdoc/>
    public bool IsSessionUnlocked()
    {
        nint buffer = 0;
        try
        {
            if (_query(0, CurrentSession, ExtendedSessionInformation, out buffer, out var bytes) == 0 || buffer == 0 || bytes < MinimumInformationBytes)
            {
                return false;
            }

            return Marshal.ReadInt32(buffer) == 1
                && Marshal.ReadInt32(buffer, StateOffset) == 0
                && Marshal.ReadInt32(buffer, FlagsOffset) == 1;
        }
        finally
        {
            if (buffer != 0)
            {
                _free(buffer);
            }
        }
    }

    /// <inheritdoc/>
    public bool Register(nint window) => _register(window, 0) != 0;

    /// <inheritdoc/>
    public void Unregister(nint window) => _ = _unregister(window);
}
