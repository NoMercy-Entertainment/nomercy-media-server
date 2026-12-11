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
using NoMercy.Api.Components;
using NoMercy.Api.Controllers.V1.Media;
using NoMercy.Authorization;
using NoMercy.Database.Queries.Jobs;
using NoMercy.Pages.Media;
using NoMercy.Queue.MediaServer.Jobs;
using NoMercy.Rune;

namespace NoMercy.Api.Controllers.V1.Dashboard;

/// <summary>The jobs the server works on now. Only the owner sees them: a job names files and titles.
/// The list loads with the page; each line then follows its own job room for live progress.</summary>
[Tags("Dashboard Jobs")]
[Page("pages/dashboard/jobs", Title = "Jobs")]
public class JobsPageController(JobQueries queries, JobsPageSettings settings) : MediaPage
{
    [Slot]
    [UpdateOn(When.PageLoad)]
    public async Task<IEnumerable<NMJobItem>> Running()
    {
        if (!ClientInfo.Account.Can(MediaPermission.Owner))
            return [];

        List<RunningJobRow> rows = await queries.Running(settings.ListSize, Aborted);

        return rows.Select(NMJobItem.From);
    }
}
