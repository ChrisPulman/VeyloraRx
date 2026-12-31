// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace VeyloraRx.Clipboard;

/// <summary>A snapshot held only in process memory.</summary>
/// <param name="Id">The entry identifier.</param>
/// <param name="Text">The Unicode text.</param>
/// <param name="IsPinned">Whether automatic eviction is disabled.</param>
[DebuggerDisplay("{Id} Pinned={IsPinned}")]
public sealed record ClipboardEntry(Guid Id, string Text, bool IsPinned);
