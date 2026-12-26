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
using Microsoft.AspNetCore.Mvc;
using NoMercy.Authorization;
using NoMercy.Database.Models.Queue;
using NoMercy.Database.Queries.Jobs;
using NoMercy.Kit;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Media;
using NoMercy.Queue.MediaServer.Jobs;
using NoMercy.Rune;

namespace NoMercy.Pages.Dashboard;

/// <summary>The jobs the server works on now. Only the owner sees them: a job names files and titles.
/// The list loads again when a job starts or ends; each line follows its own job room for progress.</summary>
[Authorize(Policy = MediaPermissionKeys.TasksManage)]
[Tags("Dashboard Jobs")]
[Page("pages/dashboard/jobs", Title = "dashboard.jobs.title")]
public class JobsPageController(
    JobQueries queries,
    JobsPageSettings settings,
    IEncoderQueueWrites encoderQueue
) : MediaPage
{
    public const string PauseId = "pause-encoder";
    public const string ResumeId = "resume-encoder";

    // One button that shows what pressing it does now.
    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<QueueJob>]
    public NMButton Encoder() =>
        encoderQueue.IsPaused() switch
        {
            true => new NMButton()
                .WithLabel("dashboard.jobs.resume_encoding")
                .WithOn(
                    Triggers.Press,
                    UiActions.Request<JobsPageController>(ResumeId, nameof(ResumeEncoder))
                ),
            false => new NMButton()
                .WithLabel("dashboard.jobs.pause_encoding")
                .WithOn(
                    Triggers.Press,
                    UiActions.Request<JobsPageController>(PauseId, nameof(PauseEncoder))
                ),
        };

    [HttpPost("encoder/pause")]
    public async Task<WriteAnswer> PauseEncoder()
    {
        await encoderQueue.Pause(Aborted);
        return await Changed<QueueJob>("dashboard.jobs.encoding_paused");
    }

    [HttpPost("encoder/resume")]
    public async Task<WriteAnswer> ResumeEncoder()
    {
        await encoderQueue.Resume(Aborted);
        return await Changed<QueueJob>("dashboard.jobs.encoding_resumed");
    }

    // The kit line has no tablet case yet: a tablet keeps the app's own jobs list.
    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<QueueJob>]
    public async Task<IEnumerable<NMJobItem>> Running()
    {
        if (!ClientInfo.Account.Can(MediaPermissionKeys.ServerWorkload))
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
