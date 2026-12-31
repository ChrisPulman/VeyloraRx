// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace VeyloraRx.Events;

/// <summary>Receives a native window event.</summary>
/// <param name="hook">The hook.</param>
/// <param name="eventType">The event type.</param>
/// <param name="window">The affected window.</param>
/// <param name="objectId">The object identifier.</param>
/// <param name="childId">The child identifier.</param>
/// <param name="thread">The event thread.</param>
/// <param name="time">The event time.</param>
[UnmanagedFunctionPointer(CallingConvention.Winapi)]
internal delegate void WinEventCallback(nint hook, uint eventType, nint window, int objectId, int childId, uint thread, uint time);
