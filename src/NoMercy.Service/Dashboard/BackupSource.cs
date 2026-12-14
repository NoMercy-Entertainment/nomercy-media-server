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

using NoMercy.Data.ServerBackups;
using NoMercy.Pages.Dashboard.Admin;

namespace NoMercy.Service.Dashboard;

/// <summary>The same sets as the old backups endpoint: it reads the same backup service.</summary>
public sealed class BackupSource(IBackupService backups) : IBackupSource
{
    public async Task<IReadOnlyList<BackupRow>> List(CancellationToken cancellationToken) =>
        [.. (await backups.ListAsync(cancellationToken)).Select(RowOf)];

    public static BackupRow RowOf(BackupSetSummary set) =>
        new(
            set.Id,
            set.CreatedAt,
            set.Reason,
            set.ServerVersion,
            set.SizeBytes,
            set.Databases.Count,
            set.ConfigFileCount
        );
}
