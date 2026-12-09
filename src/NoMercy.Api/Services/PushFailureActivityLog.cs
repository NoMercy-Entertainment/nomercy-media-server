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

using NoMercy.Database.Activity;
using NoMercy.Database.Models.Users;
using NoMercy.Notifications.Push;

namespace NoMercy.Api.Services;

/// <summary>Shows lost push notifications in the activity log.</summary>
public class PushFailureActivityLog(IActivityLogger activityLogger) : IPushFailureLog
{
    public Task RecordFailureAsync(string step, string reason) =>
        activityLogger.LogSystemAsync(
            ActivityCategory.Failure,
            "push.failed",
            success: false,
            errorCode: reason,
            metadata: new { step, reason }
        );

    public Task RecordDroppedAsync(int count) =>
        activityLogger.LogSystemAsync(
            ActivityCategory.Failure,
            "push.dropped",
            success: false,
            errorCode: "queue_full",
            metadata: new { count }
        );
}
