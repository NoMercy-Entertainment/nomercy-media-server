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

using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using NoMercy.Api.Controllers.V1.Media;
using NoMercy.Authorization;
using NoMercy.Database.Queries.Jobs;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media;
using NoMercy.Queue.MediaServer.Jobs;
using NoMercy.Rune;

namespace NoMercy.Api.Controllers.V1.Dashboard;

/// <summary>The jobs the server works on now. Only the owner sees them: a job names files and titles.
/// The list loads with the page; each line then follows its own job room for live progress.</summary>
[Authorize(Policy = "Moderator")]
[Tags("Dashboard Jobs")]
[Page("pages/dashboard/jobs", Title = "Jobs")]
public class JobsPageController(JobQueries queries, JobsPageSettings settings) : MediaPage
{
    // The kit line has no tablet case yet: a tablet keeps the app's own jobs list.
    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad)]
    public async Task<IEnumerable<NMJobItem>> Running()
    {
        if (!ClientInfo.Account.Can(MediaPermission.Owner))
            return [];

        List<RunningJobRow> rows = await queries.Running(settings.ListSize, Aborted);

        return rows.Select(Item);
    }

    // The start goes out raw, as UTC ISO text; the app writes it for the reader.
    private static NMJobItem Item(RunningJobRow row) =>
        new NMJobItem()
            .WithId($"job_{row.Id}")
            .WithJobId(row.Id)
            .WithQueue(row.Queue)
            .WithStartedAt(
                DateTime
                    .SpecifyKind(row.StartedAt, DateTimeKind.Utc)
                    .ToString("O", CultureInfo.InvariantCulture)
            );
}
