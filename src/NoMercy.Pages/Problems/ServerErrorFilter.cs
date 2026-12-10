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
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using NoMercy.Problems;

namespace NoMercy.Pages.Problems;

/// <summary>Answers a <see cref="ServerError"/> from a controller as its catalogue problem; every other exception stays with the host.</summary>
public sealed class ServerErrorFilter : IExceptionFilter
{
    public void OnException(ExceptionContext context)
    {
        if (context.Exception is not ServerError error)
            return;

        HttpContext http = context.HttpContext;
        context.Result = new ContentResult
        {
            Content = ProblemAnswer.Write(error, http.Request.Path, http.TraceIdentifier),
            ContentType = ProblemAnswer.MediaType,
            StatusCode = error.Code.Status,
        };
        context.ExceptionHandled = true;
    }
}
