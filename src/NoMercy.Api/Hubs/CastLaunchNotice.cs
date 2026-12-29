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

using NoMercy.Networking.Messaging;
using NoMercy.Setup.Cast;

namespace NoMercy.Api.Hubs;

// A launch runs after the hub already answered the sender, so its failure needs a message of
// its own. Released apps register no handler for it.
public static class CastLaunchNotice
{
    public const string Event = "CastLaunchFailed";

    public const string TargetUnreachable = "cast_target_unreachable";
    public const string StartFailed = "cast_start_failed";

    public static bool IsFailure(CastLaunchOutcome outcome) =>
        outcome
            is CastLaunchOutcome.NoAddress
                or CastLaunchOutcome.NoReceiver
                or CastLaunchOutcome.Failed;

    public static Task SendAsync(
        IClientMessenger messenger,
        string hub,
        Guid userId,
        string deviceId,
        CastLaunchOutcome outcome
    )
    {
        string? code = outcome switch
        {
            CastLaunchOutcome.NoAddress or CastLaunchOutcome.NoReceiver => TargetUnreachable,
            CastLaunchOutcome.Failed => StartFailed,
            _ => null,
        };

        return code is null
            ? Task.CompletedTask
            : messenger.SendTo(Event, hub, userId, new CastLaunchFailureDto(deviceId, code));
    }
}
