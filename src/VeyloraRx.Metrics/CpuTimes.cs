// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace VeyloraRx.Metrics;

/// <summary>Accumulated system CPU times.</summary>
/// <param name="Idle">Idle time.</param>
/// <param name="Kernel">Kernel time, including idle time.</param>
/// <param name="User">User time.</param>
internal readonly record struct CpuTimes(ulong Idle, ulong Kernel, ulong User);
