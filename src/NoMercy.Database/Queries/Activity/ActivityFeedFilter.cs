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

/// <summary>Who reads the feed, what they narrow it to, and the row it goes on after. Only the owner
/// may name another user.</summary>
public sealed record ActivityFeedFilter(
    Guid ViewerId,
    bool ViewerIsOwner,
    Guid? UserId = null,
    Ulid? DeviceId = null,
    ActivityCategory? Category = null,
    bool ProblemsOnly = false,
    ActivityCursor? After = null
);
