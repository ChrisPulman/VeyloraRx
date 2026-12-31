// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace VeyloraRx.Ipc;

/// <summary>A shell response.</summary>
/// <param name="RequestId">Request correlation identifier.</param>
/// <param name="Status">ok, handed_off, pending, or error.</param>
/// <param name="Revision">Effective state revision.</param>
/// <param name="Result">Safe display result.</param>
/// <param name="Error">Failure information.</param>
[DebuggerDisplay("{Status,nq}")]
public sealed record IpcResponse(string RequestId, string Status, long Revision = 0, string? Result = null, IpcError? Error = null);
