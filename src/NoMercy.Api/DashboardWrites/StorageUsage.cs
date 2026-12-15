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

using NoMercy.Api.Services;
using NoMercy.Pages.Dashboard.Actions;

namespace NoMercy.Api.DashboardWrites;

/// <summary>The storage usage the dashboard shows; it asks the same services as the old storage route.</summary>
public sealed class StorageUsage(
    IStorageReportService report,
    IStorageCleanupService cleanup,
    IStorageSettingsService settings
) : IStorageUsage
{
    public async Task<UsageReport> Report(CancellationToken ct)
    {
        StorageReport read = await report.ReadAsync(ct);
        return new(
            [.. read.Parts.Select(part => new UsagePart(part.Id, part.Group, part.Bytes, part.ReclaimableBytes))],
            read.FreeDiskBytes
        );
    }

    public StorageSettingsPatch Settings()
    {
        StorageSettings read = settings.Read();
        return new()
        {
            DatabaseHour = read.DatabaseHour,
            FailedJobRetentionDays = read.FailedJobRetentionDays,
            BackupRetainCount = read.BackupRetainCount,
            ImageCacheMaxMegabytes = read.ImageCacheMaxMegabytes,
            ImageCacheOrphanGraceDays = read.ImageCacheOrphanGraceDays,
            ImageCacheHour = read.ImageCacheHour,
            BackupPruneHandMadeCopies = read.BackupPruneHandMadeCopies,
        };
    }

    public async Task<WriteResult<long>> Cleanup(bool includeHandMadeCopies, CancellationToken ct) =>
        await cleanup.RunAsync(includeHandMadeCopies, ct) switch
        {
            null => WriteResult<long>.Refused(
                WriteStatus.Conflict,
                "A clean-up or the nightly maintenance is already running."
            ),
            { } result => WriteResult<long>.Done(result.TotalBytesFreed, "Clean-up finished"),
        };

    public async Task<WriteResult<bool>> Save(Guid userId, StorageSettingsPatch value, CancellationToken ct)
    {
        StorageSettingsChange change = await settings.ApplyAsync(value, userId);
        return (change.Problem, change.Settings) switch
        {
            (null, not null) => WriteResult<bool>.Done(change.RestartRequired, "Settings saved"),
            _ => WriteResult<bool>.Refused(
                WriteStatus.BadRequest,
                change.Problem ?? "The settings could not be changed."
            ),
        };
    }
}
