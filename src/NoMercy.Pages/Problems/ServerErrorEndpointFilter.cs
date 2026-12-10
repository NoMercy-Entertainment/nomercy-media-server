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

using System.Text;
using Microsoft.AspNetCore.Http;
using NoMercy.Problems;

namespace NoMercy.Pages.Problems;

/// <summary>The minimal-API twin of <see cref="ServerErrorFilter"/>. A problem is never cached.</summary>
public sealed class ServerErrorEndpointFilter : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(
        EndpointFilterInvocationContext context,
        EndpointFilterDelegate next
    )
    {
        try
        {
            return await next(context);
        }
        catch (ServerError error)
        {
            HttpContext http = context.HttpContext;
            http.Response.Headers.CacheControl = "no-store";

            return Results.Content(
                ProblemAnswer.Write(error, http.Request.Path, http.TraceIdentifier),
                ProblemAnswer.MediaType,
                Encoding.UTF8,
                error.Code.Status
            );
        }
    }
}
