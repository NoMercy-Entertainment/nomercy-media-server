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
using NoMercy.Api.Hubs;
using NoMercy.Api.Services.Music;
using NoMercy.Realtime.Playback;
using static NoMercy.Service.Realtime.PlaybackPayload;

namespace NoMercy.Service.Realtime;

/// <summary>Runs one /realtime music request on the music commands; the payload keys are the old hub parameter names.</summary>
internal static class MusicPlaybackRequests
{
    private const string GetState = "GetStateCommand";

    private delegate Task<PlaybackResult> Request(MusicPlaybackCommands commands, JToken? payload);

    private static readonly Dictionary<string, Request> Session = new()
    {
        ["StartPlaybackCommand"] = (commands, payload) =>
            Answer(
                commands.StartPlaybackCommand(
                    Arg<string>(payload, "type"),
                    Arg<Guid?>(payload, "listId"),
                    Arg<Guid?>(payload, "trackId")
                )
            ),
        [GetState] = (commands, _) =>
            Task.FromResult(PlaybackResults.WithState(commands.GetStateCommand())),
        ["PlaybackCommand"] = (commands, payload) =>
            Answer(
                commands.PlaybackCommand(Arg<string>(payload, "command"), Member(payload, "data"))
            ),
    };

    private static readonly Dictionary<string, Request> Position = new()
    {
        ["CurrentTimeCommand"] = (commands, payload) =>
            Answer(commands.CurrentTimeCommand(Arg<int?>(payload, "time"))),
        ["ReportPositionCommand"] = (commands, payload) =>
            Answer(commands.ReportPositionCommand(Arg<int?>(payload, "positionMs"))),
        ["ReportPositionAtCommand"] = (commands, payload) =>
            Answer(
                commands.ReportPositionAtCommand(
                    Arg<int?>(payload, "positionMs"),
                    Arg<long?>(payload, "capturedAtMs")
                )
            ),
        ["CurrentTimeForItemCommand"] = (commands, payload) =>
            Answer(
                commands.CurrentTimeForItemCommand(
                    Arg<double?>(payload, "seconds"),
                    Arg<string>(payload, "itemId")
                )
            ),
        ["ReportPositionForItemCommand"] = (commands, payload) =>
            Answer(
                commands.ReportPositionForItemCommand(
                    Arg<long?>(payload, "positionMs"),
                    Arg<string>(payload, "itemId")
                )
            ),
    };

    private static readonly Dictionary<string, Request> Crossfade = new()
    {
        ["CrossfadeStartCommand"] = (commands, payload) =>
            Answer(commands.CrossfadeStartCommand(Arg<int?>(payload, "fadeDurationMs"))),
        ["CrossfadeCompleteCommand"] = (commands, payload) =>
            Answer(commands.CrossfadeCompleteCommand(Arg<Guid?>(payload, "newTrackId"))),
        ["CrossfadeCompleteAtCommand"] = (commands, payload) =>
            Answer(
                commands.CrossfadeCompleteAtCommand(
                    Arg<Guid?>(payload, "newTrackId"),
                    Arg<int?>(payload, "positionMs")
                )
            ),
    };

    private static readonly Dictionary<string, Request> Devices = new()
    {
        ["ChangeDeviceCommand"] = (commands, payload) =>
            Answer(commands.ChangeDeviceCommand(Arg<string>(payload, "deviceId"))),
        ["ChangeVolumeCommand"] = (commands, payload) =>
            Answer(commands.ChangeVolumeCommand(Arg<int?>(payload, "volume"))),
        ["SetDeviceVolumeCommand"] = (commands, payload) =>
            Answer(
                commands.SetDeviceVolumeCommand(
                    Arg<string>(payload, "deviceId"),
                    Arg<int?>(payload, "volume")
                )
            ),
    };

    private static readonly Dictionary<string, Request> Requests = new[]
    {
        Session,
        Position,
        Crossfade,
        Devices,
    }
        .SelectMany(group => group)
        .ToDictionary(request => request.Key, request => request.Value);

    /// <summary>Every request but the state read acts on the calling device, so it needs one.</summary>
    public static bool NeedsDevice(string method) =>
        method != GetState && Requests.ContainsKey(method);

    public static Task<PlaybackResult> Run(
        MusicPlaybackCommands commands,
        string method,
        JToken? payload
    )
    {
        if (!Requests.TryGetValue(method, out Request? request))
            return Task.FromResult(
                new PlaybackResult(PlaybackResults.NotFound, "Unknown music request")
            );

        return request(commands, payload);
    }

    private static async Task<PlaybackResult> Answer(Task<HubCommandResult> command) =>
        PlaybackResults.Of(await command);
}
