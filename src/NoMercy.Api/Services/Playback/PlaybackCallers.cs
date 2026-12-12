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

using Microsoft.AspNetCore.Http;
using NoMercy.Api.Services.Cast;
using NoMercy.Authorization;
using NoMercy.Networking;

namespace NoMercy.Api.Services.Playback;

/// <summary>Reads the caller of a command from the hub it arrived on.</summary>
public static class PlaybackCallers
{
    public static PlaybackCaller Of(ConnectionHub hub, IHttpContextAccessor http) =>
        new(
            hub.Context.User.UserId(),
            hub.Context.ConnectionId,
            hub.GetLanguageFromContext(),
            hub.GetCountryFromContext(),
            http.HttpContext?.Request.Headers.AcceptLanguage.ToString(),
            CallerBearer.From(hub.Context),
            hub.EndpointName
        );
}
