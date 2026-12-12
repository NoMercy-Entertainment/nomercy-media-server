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

using NoMercy.Api.Hubs;
using NoMercy.Realtime.Playback;

namespace NoMercy.Service.Realtime;

/// <summary>Turns what the hub commands answer into what /realtime replies with.</summary>
internal static class PlaybackResults
{
    public const int Ok = 200;
    public const int Invalid = 400;
    public const int Forbidden = 403;
    public const int NotFound = 404;
    public const int Failed = 500;
    public const int NotImplemented = 501;

    public static PlaybackResult Of(HubCommandResult result) =>
        new(StatusOf(result), result.Message);

    public static PlaybackResult WithState(object? state) => new(Ok, null, state);

    private static int StatusOf(HubCommandResult result) =>
        result.ErrorCode switch
        {
            null => Ok,
            "invalid_input" => Invalid,
            "forbidden" => Forbidden,
            "not_found" => NotFound,
            _ => Failed,
        };
}
