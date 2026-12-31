// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace VeyloraRx.Ipc;

/// <summary>A versioned local shell request.</summary>
/// <param name="Version">Protocol version.</param>
/// <param name="RequestId">Caller correlation identifier.</param>
/// <param name="Command">Command topic.</param>
/// <param name="Arguments">Command arguments requiring host validation.</param>
/// <param name="ExpectedRevision">Optional optimistic concurrency revision.</param>
[DebuggerDisplay("{Command,nq}")]
public sealed record IpcRequest(int Version, string RequestId, string Command, string[] Arguments, long? ExpectedRevision = null);
