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

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using NoMercy.Pages.Problems;

namespace NoMercy.Pages.Pictures;

public static class PicturesEndpoint
{
    public const string Route = "/pictures/{screen}/{width:int}/{type}/{name}";

    // Anonymous like the old /images route: an img tag sends no token. Only plain names inside SourceRoot are read.
    public static IEndpointRouteBuilder MapPictures(this IEndpointRouteBuilder endpoints)
    {
        endpoints
            .MapGet(Route, Serve)
            .AllowAnonymous()
            .AddEndpointFilter<ServerErrorEndpointFilter>();

        return endpoints;
    }

    internal static async Task<IResult> Serve(
        string screen,
        int width,
        string type,
        string name,
        HttpContext http,
        [FromServices] PictureRenditions renditions,
        [FromServices] PictureOptions options
    )
    {
        Picture picture = await renditions.For(screen, width, type, name, http.RequestAborted);

        http.Response.Headers.CacheControl =
            $"public, max-age={(long)options.CacheFor.TotalSeconds}, immutable";
        http.Response.Headers.AccessControlAllowOrigin = "*";

        return Results.Bytes(picture.Data, picture.MimeType);
    }
}
