// Copyright Amazon.com, Inc. or its affiliates. All Rights Reserved.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;

namespace AWS.AgentCore.Hosting.Internal;

/// <summary>
/// Generates trace ids from operating system randomness instead of <see cref="Activity"/>'s
/// default generator.
/// </summary>
/// <remarks>
/// The default generator is a per-thread pseudo-random generator held in process memory, so
/// sessions restored from one snapshot continue the same sequence and produce the same trace
/// ids. <see cref="System.Security.Cryptography.RandomNumberGenerator"/> is not used because on Linux it draws from OpenSSL's
/// in-process state, which can also be stale until it is reseeded. <see cref="Guid.NewGuid"/>
/// reads the operating system's generator on every call, which the platform reseeds on restore.
/// </remarks>
internal static class SnapshotSafeTraceIdGenerator
{
    /// <summary>
    /// Makes <see cref="Activity.TraceIdGenerator"/> use this generator unless a generator is
    /// already set, so one the application configured (for example an X-Ray id generator) is kept.
    /// </summary>
    internal static void InstallIfUnset()
    {
        Activity.TraceIdGenerator ??= GenerateTraceId;
    }

    internal static ActivityTraceId GenerateTraceId()
    {
        Span<byte> traceId = stackalloc byte[16];
        Span<byte> first = stackalloc byte[16];
        Span<byte> second = stackalloc byte[16];
        Guid.NewGuid().TryWriteBytes(first, bigEndian: true, out _);
        Guid.NewGuid().TryWriteBytes(second, bigEndian: true, out _);

        // A version 4 GUID fixes the version nibble in byte 6 and the variant bits in byte 8.
        // Skip those two bytes so every bit of the trace id is random.
        first[..6].CopyTo(traceId);
        traceId[6] = first[7];
        first[9..].CopyTo(traceId[7..]);
        second[..2].CopyTo(traceId[14..]);

        return ActivityTraceId.CreateFromBytes(traceId);
    }
}
