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

namespace NoMercy.Pages.Dashboard.Actions;

/// <summary>One named part of what the server's data uses on disk, in bytes.</summary>
public sealed record UsagePart(string Id, string Group, long Bytes, long ReclaimableBytes);

/// <summary>What the server's data uses on disk, and the free space of the disk when it is known.</summary>
public sealed record UsageReport(IReadOnlyList<UsagePart> Parts, long? FreeDiskBytes);

/// <summary>The storage usage reads and writes of the dashboard; the old storage route calls the same services.</summary>
public interface IStorageUsage
{
    Task<UsageReport> Report(CancellationToken ct);

    /// <summary>The settings of the nightly maintenance as they are now.</summary>
    StorageSettingsPatch Settings();

    /// <summary>Runs the clean-up now. The data is the bytes it freed; a conflict when a clean-up already runs.</summary>
    Task<WriteResult<long>> Cleanup(bool includeHandMadeCopies, CancellationToken ct);

    /// <summary>Saves the settings that are set. The data tells whether a restart is needed.</summary>
    Task<WriteResult<bool>> Save(Guid userId, StorageSettingsPatch settings, CancellationToken ct);
}
