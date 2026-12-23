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

using NoMercy.Database.Models.Users;

namespace NoMercy.Database.Queries.Activity;

/// <summary>One line of the activity feed, with the names of who and on what.</summary>
public sealed record ActivityFeedRow(
    int Id,
    ActivityCategory Category,
    string Type,
    DateTime Time,
    bool Success,
    string? ErrorCode,
    string? Metadata,
    Guid? UserId,
    string? UserName,
    Ulid? DeviceId,
    string? DeviceName,
    string? DeviceAddress
);
