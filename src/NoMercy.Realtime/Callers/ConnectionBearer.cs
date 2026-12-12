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

using System.Net.Http.Headers;
using Microsoft.AspNetCore.Http;

namespace NoMercy.Realtime.Callers;

/// <summary>The bearer a connection presented: the access_token query first (SignalR clients send it there), then the Authorization header.</summary>
internal static class ConnectionBearer
{
    private const string TokenQuery = "access_token";

    public static string? From(HttpContext? http) =>
        http switch
        {
            null => null,
            _ => FromQuery(http.Request) ?? FromHeader(http.Request),
        };

    public static string? FromHeader(HttpRequest request) =>
        AuthenticationHeaderValue.TryParse(
            request.Headers.Authorization,
            out AuthenticationHeaderValue? header
        ) switch
        {
            true => BearerParameter(header),
            false => null,
        };

    private static string? BearerParameter(AuthenticationHeaderValue? header) =>
        header?.Scheme.Equals("Bearer", StringComparison.OrdinalIgnoreCase) switch
        {
            true => header.Parameter,
            _ => null,
        };

    private static string? FromQuery(HttpRequest request) =>
        request.Query[TokenQuery].FirstOrDefault() switch
        {
            { Length: > 0 } token => token,
            _ => null,
        };
}
