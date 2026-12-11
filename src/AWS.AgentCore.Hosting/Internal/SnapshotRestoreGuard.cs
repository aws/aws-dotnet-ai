// Copyright Amazon.com, Inc. or its affiliates. All Rights Reserved.
// SPDX-License-Identifier: Apache-2.0

namespace AWS.AgentCore.Hosting.Internal;

/// <summary>
/// Reseeds OpenSSL's random state the first time a restored runtime session handles a request.
/// </summary>
/// <remarks>
/// AgentCore Runtime platform version V2 starts each session by restoring a snapshot of the
/// agent process, and runs no code at restore time. Each session is its own process, so the first
/// invocation that carries a session id this process has not seen marks the first request after
/// a restore. Requests that carry no session id (such as local development) are ignored.
/// </remarks>
internal sealed class SnapshotRestoreGuard
{
    private readonly Func<bool> _reseed;
    private readonly object _gate = new();
    private string? _lastSessionId;

    public SnapshotRestoreGuard(Func<bool>? reseed = null)
    {
        _reseed = reseed ?? OpenSslRandom.TryReseed;
    }

    /// <summary>
    /// Reseeds when <paramref name="sessionId"/> differs from the last one seen. Concurrent first
    /// requests wait for the reseed to finish before they continue.
    /// </summary>
    public void OnInvocation(string? sessionId)
    {
        if (sessionId is null || string.Equals(Volatile.Read(ref _lastSessionId), sessionId, StringComparison.Ordinal))
            return;

        lock (_gate)
        {
            if (string.Equals(_lastSessionId, sessionId, StringComparison.Ordinal))
                return;

            _reseed();
            Volatile.Write(ref _lastSessionId, sessionId);
        }
    }
}
