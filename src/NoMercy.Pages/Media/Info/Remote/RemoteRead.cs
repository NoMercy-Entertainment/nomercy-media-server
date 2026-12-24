// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using NoMercy.NmSystem.SystemCalls;
using Serilog.Events;

namespace NoMercy.Pages.Media.Info.Remote;

/// <summary>One question to TMDB that may fail without failing the page.</summary>
internal static class RemoteRead
{
    // A provider that is down is the same answer as a record that is not there, as the old endpoints give.
    // The failure is logged: it is the only trace of why something is missing.
    public static async Task<T?> TryAsync<T>(
        string kind,
        int id,
        Func<Task<T?>> read,
        CancellationToken ct
    )
        where T : class
    {
        try
        {
            return await read();
        }
        catch (Exception failure) when (!ct.IsCancellationRequested)
        {
            Logger.MovieDb($"TMDB {kind} {id} failed: {failure.Message}", LogEventLevel.Warning);
            return null;
        }
    }
}
