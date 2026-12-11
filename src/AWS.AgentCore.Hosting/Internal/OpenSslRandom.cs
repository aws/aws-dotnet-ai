// Copyright Amazon.com, Inc. or its affiliates. All Rights Reserved.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.InteropServices;

namespace AWS.AgentCore.Hosting.Internal;

/// <summary>
/// Reseeds OpenSSL's in-process random number generator.
/// </summary>
/// <remarks>
/// On Linux, <c>System.Security.Cryptography.RandomNumberGenerator</c> and TLS draw from OpenSSL's
/// own generator, which keeps its state in process memory. A runtime that starts every session
/// from a memory snapshot (AgentCore Runtime platform version V2) restores that state in every
/// session if OpenSSL generated any random bytes before the snapshot, so sessions can see
/// identical "random" values. Reseeding after the restore removes the shared state.
/// </remarks>
internal static class OpenSslRandom
{
    // Soname of the libcrypto that .NET loads, newest first. Loading by soname returns the
    // library already mapped into the process rather than loading a second copy.
    private static readonly string[] LibraryNames = ["libcrypto.so.3", "libcrypto.so.1.1", "libcrypto.so"];

    /// <summary>
    /// Calls OpenSSL's <c>RAND_poll</c>, which reseeds its primary generator from the operating
    /// system; the per-thread generators reseed from it on their next use.
    /// </summary>
    /// <returns><c>true</c> when OpenSSL reported success; <c>false</c> when this is not Linux,
    /// libcrypto is not available, or the call failed. Never throws.</returns>
    internal static unsafe bool TryReseed()
    {
        if (!OperatingSystem.IsLinux())
            return false;

        try
        {
            foreach (var name in LibraryNames)
            {
                if (!NativeLibrary.TryLoad(name, out var library))
                    continue;

                try
                {
                    if (NativeLibrary.TryGetExport(library, "RAND_poll", out var randPoll))
                        return ((delegate* unmanaged<int>)randPoll)() == 1;
                }
                finally
                {
                    NativeLibrary.Free(library);
                }
            }
        }
        catch (Exception)
        {
            // Reseeding is a best-effort safeguard; never fail a request because of it.
        }

        return false;
    }
}
