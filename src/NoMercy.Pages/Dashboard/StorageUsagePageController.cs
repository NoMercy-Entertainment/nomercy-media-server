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
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json;
using NoMercy.Authorization;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Forms;
using NoMercy.Pages.Dashboard.Tables;
using NoMercy.Rune;

namespace NoMercy.Pages.Dashboard;

/// <summary>What the clean-up form sends.</summary>
public sealed record CleanupForm
{
    [JsonProperty("include_hand_made_copies")]
    public bool IncludeHandMadeCopies { get; init; }
}

/// <summary>What the server's data uses on disk, a clean-up and the settings of the nightly maintenance. Only a caller who manages storage reaches it.</summary>
[Authorize(Policy = MediaPermissionKeys.StorageManage)]
[Tags("Dashboard Storage Usage")]
[Page("pages/dashboard/storage/usage", Title = "dashboard.storage_usage.title")]
public class StorageUsagePageController(IStorageUsage usage) : StatusPage
{
    public const string CleanupId = "cleanup";
    public const string SaveId = "save-storage-settings";

    private static readonly TableSort BySize = new() { Key = "bytes", Descending = true };

    private static readonly IReadOnlyList<Column<UsagePart>> Columns =
    [
        new("id", "dashboard.storage_usage.part", ColumnKind.Text, row => row.Id),
        new("group", "dashboard.storage_usage.group", ColumnKind.Text, row => row.Group),
        new("bytes", "common.size", ColumnKind.Size, row => Raw.Number(row.Bytes)),
        new("reclaimable", "dashboard.storage_usage.can_be_freed", ColumnKind.Size, row =>
            Raw.Number(row.ReclaimableBytes)
        ),
    ];

    [Slot]
    [UpdateOn<UsageReport>]
    [UpdateOn(When.PageLoad)]
    [ShowFor(Screen.Desktop, Screen.Phone, Screen.Tv)]
    public Task<NMDataTable?> Parts([FromBody] TableSort? sort) =>
        TableOf(
            MediaPermissionKeys.StorageManage,
            async () => (await usage.Report(Aborted)).Parts,
            Columns,
            part => part.Id,
            sort,
            BySize
        );

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<UsageReport>]
    public async Task<NMDataTable?> Disk()
    {
        UsageReport report = await usage.Report(Aborted);

        return Facts(MediaPermissionKeys.StorageManage, ColumnKind.Size, () =>
            report.FreeDiskBytes switch
            {
                { } free =>
                [
                    new("free", "dashboard.storage_usage.free_disk_space", Raw.Number(free)),
                ],
                null => [],
            }
        );
    }

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad)]
    public NMContainer CleanupAction() =>
        FormFields.Form(
            "dashboard.storage_usage.clean_up_now",
            UiActions.Request<StorageUsagePageController>(CleanupId, nameof(Cleanup)),
            FormFields.Toggle(
                "include_hand_made_copies",
                "dashboard.storage_usage.include_manual_copies"
            )
        );

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<UsageReport>]
    public NMContainer Settings()
    {
        StorageSettingsPatch now = usage.Settings();

        return FormFields.Form(
            "dashboard.storage_usage.nightly_maintenance",
            UiActions.Request<StorageUsagePageController>(SaveId, nameof(Save)),
            [
                .. RetentionFields(now),
                .. ImageCacheFields(now),
            ]
        );
    }

    private static IComponent[] RetentionFields(StorageSettingsPatch now) =>
        [
            FormFields.Number(
                "database_hour",
                "dashboard.storage_usage.database_maintenance_hour",
                now.DatabaseHour ?? 0
            ),
            FormFields.Number(
                "failed_job_retention_days",
                "dashboard.storage_usage.failed_job_days",
                now.FailedJobRetentionDays ?? 0
            ),
            FormFields.Number(
                "backup_retain_count",
                "dashboard.storage_usage.backups_to_keep",
                now.BackupRetainCount ?? 0
            ),
        ];

    private static IComponent[] ImageCacheFields(StorageSettingsPatch now) =>
        [
            FormFields.Number(
                "image_cache_max_megabytes",
                "dashboard.storage_usage.image_cache_limit",
                now.ImageCacheMaxMegabytes ?? 0
            ),
            FormFields.Number(
                "image_cache_orphan_grace_days",
                "dashboard.storage_usage.orphaned_image_days",
                now.ImageCacheOrphanGraceDays ?? 0
            ),
            FormFields.Number(
                "image_cache_hour",
                "dashboard.storage_usage.image_cache_hour",
                now.ImageCacheHour ?? 0
            ),
            FormFields.Toggle(
                "backup_prune_hand_made_copies",
                "dashboard.storage_usage.prune_manual_copies",
                now.BackupPruneHandMadeCopies ?? false
            ),
        ];

    [HttpPost("cleanup")]
    public async Task<WriteAnswer> Cleanup([FromBody] CleanupForm form)
    {
        WriteResult<long> result = await usage.Cleanup(form.IncludeHandMadeCopies, Aborted);
        result.OrThrow();
        return await Tell(Change.Of<UsageReport>(), "dashboard.storage_usage.cleanup_done");
    }

    [HttpPost("save")]
    public async Task<WriteAnswer> Save([FromBody] StorageSettingsPatch settings)
    {
        WriteResult<bool> result = await usage.Save(ClientInfo.Account.UserId(), settings, Aborted);
        result.OrThrow();
        return await Tell(Change.Of<UsageReport>(), "dashboard.storage_usage.settings_saved");
    }
}
