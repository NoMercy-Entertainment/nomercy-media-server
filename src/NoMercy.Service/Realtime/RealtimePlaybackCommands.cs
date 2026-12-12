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
using NoMercy.Api.Services.Music;
using NoMercy.Api.Services.Playback;
using NoMercy.Api.Services.Video;
using NoMercy.Authorization;
using NoMercy.Networking.Messaging;
using NoMercy.NmSystem.Extensions;
using NoMercy.Realtime.Playback;

namespace NoMercy.Service.Realtime;

/// <summary>Runs the /realtime playback requests on the same services the old video and music hubs use.</summary>
internal sealed class RealtimePlaybackCommands(
    IServiceScopeFactory scopes,
    IUserCache users,
    ConnectedClients clients,
    ILogger<VideoPlaybackCommands> videoLogger,
    ILogger<MusicPlaybackCommands> musicLogger
) : IPlaybackCommands
{
    private const string VideoHub = "videoHub";
    private const string MusicHub = "musicHub";
    private const string DefaultCountry = "US";

    public async Task<PlaybackResult> Run(PlaybackKind kind, PlaybackCall call)
    {
        if (kind == PlaybackKind.Video)
            return await RunVideo(call);
        if (kind == PlaybackKind.Music)
            return await RunMusic(call);

        return new(NoPlaybackCommands.NotImplemented, "Playback is not wired for this kind");
    }

    private async Task<PlaybackResult> RunVideo(PlaybackCall call)
    {
        await using AsyncServiceScope scope = scopes.CreateAsyncScope();
        VideoPlaybackCommands commands = new(
            scope.ServiceProvider.GetRequiredService<VideoPlaybackParts>(),
            users,
            videoLogger,
            CallerOf(call, VideoHub, OpenConnectionOf(call, VideoHub) ?? call.ConnectionId)
        );

        return await VideoPlaybackRequests.Run(commands, call.Method, call.Payload);
    }

    // A music command acts on the calling device's open hub connection; a request without one is refused.
    private async Task<PlaybackResult> RunMusic(PlaybackCall call)
    {
        string? connection = OpenConnectionOf(call, MusicHub);
        if (connection is null && MusicPlaybackRequests.NeedsDevice(call.Method))
            return new(PlaybackResults.Conflict, "No open music hub connection for this device");

        await using AsyncServiceScope scope = scopes.CreateAsyncScope();
        MusicPlaybackCommands commands = new(
            scope.ServiceProvider.GetRequiredService<MusicPlaybackParts>(),
            users,
            musicLogger,
            CallerOf(call, MusicHub, connection ?? call.ConnectionId)
        );

        return await MusicPlaybackRequests.Run(commands, call.Method, call.Payload);
    }

    private static PlaybackCaller CallerOf(PlaybackCall call, string hub, string connection) =>
        new(
            call.OwnerId,
            connection,
            LanguageOf(call.AcceptLanguage),
            DefaultCountry,
            call.AcceptLanguage,
            null,
            "/" + hub
        );

    // The commands find the calling device through its hub connection; with none, they act without a device.
    private string? OpenConnectionOf(PlaybackCall call, string hub) =>
        clients
            .ConnectionsFor(call.OwnerId, hub)
            .Where(connection => IsDevice(connection.Value.DeviceId, call.DeviceId))
            .Select(connection => connection.Key)
            .FirstOrDefault();

    private static bool IsDevice(string connected, string? requested) =>
        string.Equals(connected, requested, StringComparison.OrdinalIgnoreCase);

    private static string LanguageOf(string? acceptLanguage) =>
        acceptLanguage?.Split('_').FirstOrDefault()
        ?? LocalizationHelper.CurrentLocalizer.TargetLanguage;
}
