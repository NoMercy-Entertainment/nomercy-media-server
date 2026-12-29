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

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace NoMercy.Pages.Problems;

/// <summary>POST /api/v1/frame/problems: an app tells what it could not draw of the pages it got.</summary>
[ApiController]
[Authorize]
[Route("api/v{version:apiVersion}/frame/problems")]
public sealed class PageProblemsController(PageProblemReports reports) : ControllerBase
{
    private const int LargestBody = 64 * 1024;

    [HttpPost]
    [RequestSizeLimit(LargestBody)]
    public NoContentResult Post([FromBody] List<PageProblemReport> problems)
    {
        reports.Write(problems);

        return NoContent();
    }
}
