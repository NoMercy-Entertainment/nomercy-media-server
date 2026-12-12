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

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NoMercy.Api.Services.Playback;
using NoMercy.Api.Services.Video;
using NoMercy.Authorization;
using NoMercy.Networking.Messaging;
using NoMercy.NmSystem.Extensions;
using NoMercy.Realtime.Playback;

namespace NoMercy.Service.Realtime;

/// <summary>Runs the /realtime playback requests on the same services the old video hub uses.</summary>
internal sealed class RealtimePlaybackCommands(
    IServiceScopeFactory scopes,
    IUserCache users,
    ConnectedClients clients,
    ILogger<VideoPlaybackCommands> logger
) : IPlaybackCommands
{
    private const string VideoHub = "videoHub";
    private const string DefaultCountry = "US";

    public async Task<PlaybackResult> Run(PlaybackKind kind, PlaybackCall call)
    {
        if (kind != PlaybackKind.Video)
            return new(PlaybackResults.NotImplemented, "Music requests are not wired yet");

        await using AsyncServiceScope scope = scopes.CreateAsyncScope();
        VideoPlaybackCommands commands = new(
            scope.ServiceProvider.GetRequiredService<VideoPlaybackParts>(),
            users,
            logger,
            CallerOf(call)
        );

        return await VideoPlaybackRequests.Run(commands, call.Method, call.Payload);
    }

    private PlaybackCaller CallerOf(PlaybackCall call) =>
        new(
            call.OwnerId,
            HubConnectionOf(call),
            LanguageOf(call.AcceptLanguage),
            DefaultCountry,
            call.AcceptLanguage,
            null,
            "/" + VideoHub
        );

    // The commands find the calling device through its hub connection; with none, they act without a device.
    private string HubConnectionOf(PlaybackCall call) =>
        clients
            .ConnectionsFor(call.OwnerId, VideoHub)
            .Where(connection => IsDevice(connection.Value.DeviceId, call.DeviceId))
            .Select(connection => connection.Key)
            .FirstOrDefault() ?? call.ConnectionId;

    private static bool IsDevice(string connected, string? requested) =>
        string.Equals(connected, requested, StringComparison.OrdinalIgnoreCase);

    private static string LanguageOf(string? acceptLanguage) =>
        acceptLanguage?.Split('_').FirstOrDefault()
        ?? LocalizationHelper.CurrentLocalizer.TargetLanguage;
}
