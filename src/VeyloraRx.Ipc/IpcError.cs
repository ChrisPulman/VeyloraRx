// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace VeyloraRx.Ipc;

/// <summary>A safe error without private request content.</summary>
/// <param name="Code">Stable error code.</param>
/// <param name="Message">Safe explanation.</param>
[DebuggerDisplay("{Code,nq}")]
public sealed record IpcError(string Code, string Message);
