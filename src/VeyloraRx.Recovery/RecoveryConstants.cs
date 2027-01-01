// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace VeyloraRx.Recovery;

/// <summary>Windows ABI values and bounded recovery deadlines.</summary>
internal static class RecoveryConstants
{
    /// <summary>Initial delay before either surviving peer retries a stalled taskbar.</summary>
    internal const int FirstReplayDelay = 250;

    /// <summary>Final delay in the bounded exponential replay schedule.</summary>
    internal const int LastReplayDelay = 4000;

    /// <summary>Bounds asynchronous taskbar visibility confirmation.</summary>
    internal const int VisibilityAttempts = 10;

    /// <summary>Limits process image queries to read-only access.</summary>
    internal const int QueryProcessAccess = 0x1000;

    /// <summary>Bounds the process image query buffer.</summary>
    internal const int ImagePathCharacters = 512;

    /// <summary>Bounds the number of taskbars captured in the guard handshake.</summary>
    internal const int MaximumTaskbars = 128;

    /// <summary>Bounds the guard handshake shared-memory region.</summary>
    internal const int SnapshotBytes = 4096;

    /// <summary>Bounds the native window-class buffer.</summary>
    internal const int ClassNameCharacters = 64;

    /// <summary>Bounds the previous guard shutdown wait.</summary>
    internal const int GuardExitMilliseconds = 2000;

    /// <summary>Defines FirstApplicationMessage.</summary>
    internal const int FirstApplicationMessage = 0x8000;

    /// <summary>Defines LastApplicationMessage.</summary>
    internal const int LastApplicationMessage = 0xBFFF;

    /// <summary>Defines PollMilliseconds.</summary>
    internal const int PollMilliseconds = 50;

    /// <summary>Defines ExplorerPollMilliseconds.</summary>
    internal const int ExplorerPollMilliseconds = 100;

    /// <summary>Bounds the Explorer startup and taskbar readiness check together.</summary>
    internal const int ExplorerPollCount = 50;

    /// <summary>Allows an independent repair caller to wait through shell startup and ordinary replay.</summary>
    internal const int RepairTimeoutMilliseconds = GuardExitMilliseconds + (ExplorerPollCount * ExplorerPollMilliseconds);

    /// <summary>Defines ReadyTimeoutSeconds.</summary>
    internal const int ReadyTimeoutSeconds = 5;

    /// <summary>Defines TokenBytes.</summary>
    internal const int TokenBytes = 16;

    /// <summary>Defines InvalidUsage.</summary>
    internal const int InvalidUsage = 2;

    /// <summary>Defines ShowWithoutActivation.</summary>
    internal const int ShowWithoutActivation = 8;

    /// <summary>Defines SynchronizeAccess.</summary>
    internal const int SynchronizeAccess = 0x00100000;

    /// <summary>Defines EmergencyModifiers.</summary>
    internal const int EmergencyModifiers = 0x4006;

    /// <summary>Defines F11Key.</summary>
    internal const int F11Key = 0x7A;

    /// <summary>Defines WaitTimeout.</summary>
    internal const int WaitTimeout = 0x102;

    /// <summary>Number of kernel handles before the private queue in the guard wait.</summary>
    internal const uint GuardHandles = 3;

    /// <summary>Index of the independent request after the owner and release handles.</summary>
    internal const uint GuardRequest = 2;

    /// <summary>Spaces sustained-stall checks independently from emergency wakeups.</summary>
    internal const int ProbeMilliseconds = 1500;

    /// <summary>Maximum requested time for one synchronous null message.</summary>
    internal const int ProbeSliceMilliseconds = 50;

    /// <summary>Total requested time for a single watchdog observation.</summary>
    internal const int ProbeBudgetMilliseconds = 300;

    /// <summary>Defines HotKeyMessage.</summary>
    internal const int HotKeyMessage = 0x0312;
}
