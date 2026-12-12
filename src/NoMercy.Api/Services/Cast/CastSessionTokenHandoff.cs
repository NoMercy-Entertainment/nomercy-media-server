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

using NoMercy.Database.Models.Users;
using NoMercy.NmSystem.Information;
using NoMercy.Setup.Cast;

namespace NoMercy.Api.Services.Cast;

/// <summary>The one way a cast handoff mints the launch bundle for a TV.</summary>
public static class CastSessionTokenHandoff
{
    public static Task<LaunchCustomData?> MintForTvAsync(
        this CastSessionTokenService tokens,
        string? callerBearer,
        Guid userId,
        string serverUrl,
        CastIntent intent,
        string clientLocale,
        Device tv
    ) =>
        tokens.MintAsync(
            callerBearer,
            userId,
            Info.DeviceId.ToString(),
            serverUrl,
            tv.Id,
            intent,
            clientLocale,
            tv.DeviceId,
            tv.CustomName ?? tv.Name
        );
}
