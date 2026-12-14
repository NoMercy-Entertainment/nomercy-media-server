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

namespace NoMercy.Pages.Dashboard.Admin;

/// <summary>The backup sets of this server. The server implements it; a page never reaches the backup files.</summary>
public interface IBackupSource
{
    /// <summary>The published sets, newest first.</summary>
    Task<IReadOnlyList<BackupRow>> List(CancellationToken cancellationToken);

    /// <summary>The waiting restore and the last restore, as the old backups endpoint answers them.</summary>
    Task<BackupRestoreState> RestoreState(CancellationToken cancellationToken);
}
