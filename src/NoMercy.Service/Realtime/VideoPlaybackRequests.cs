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

using Newtonsoft.Json.Linq;
using NoMercy.Api.Services.Video;
using NoMercy.Realtime.Playback;
using static NoMercy.Service.Realtime.PlaybackPayload;

namespace NoMercy.Service.Realtime;

/// <summary>Runs one /realtime video request on the video commands; the payload keys are the old hub parameter names.</summary>
internal static class VideoPlaybackRequests
{
    private const string Start = "StartPlaybackCommand";

    /// <summary>Only a start reads the calling device's hub connection; the other requests need none.</summary>
    public static bool NeedsDevice(string method) => method == Start;

    public static async Task<PlaybackResult> Run(
        VideoPlaybackCommands commands,
        string method,
        JToken? payload
    ) =>
        method switch
        {
            "SetTime" => PlaybackResults.Of(await commands.SetTime(Progress(payload))),
            "RemoveWatched" => PlaybackResults.Of(await commands.RemoveWatched(Progress(payload))),
            Start => PlaybackResults.Of(
                await commands.StartPlaybackCommand(
                    Arg<string>(payload, "type"),
                    Arg<object>(payload, "listId"),
                    Arg<int?>(payload, "itemId")
                )
            ),
            "GetStateCommand" => PlaybackResults.WithState(commands.GetStateCommand()),
            "PlaybackCommand" => PlaybackResults.Of(
                await commands.PlaybackCommand(
                    Arg<string>(payload, "command"),
                    Member(payload, "data")
                )
            ),
            "ChangeDeviceCommand" => PlaybackResults.Of(
                await commands.ChangeDeviceCommand(Arg<string>(payload, "deviceId"))
            ),
            _ => new(PlaybackResults.NotFound, "Unknown video request"),
        };

    private static VideoProgressRequest Progress(JToken? payload) =>
        payload?.ToObject<VideoProgressRequest>(PlaybackPayload.Serializer) ?? new();
}
