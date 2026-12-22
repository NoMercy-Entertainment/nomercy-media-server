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

using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NoMercy.Database;
using NoMercy.Database.Models.Media;
using NoMercy.Encoder.LiveTranscode;
using NoMercy.Events;
using NoMercy.Events.Playback;

namespace NoMercy.Api.Services;

/// <inheritdoc />
public class LiveSessionActivityRecorder(
    IEventBus eventBus,
    IDbContextFactory<MediaContext> contextFactory,
    ILogger<LiveSessionActivityRecorder> logger
) : ILiveSessionActivity
{
    // A decision of direct play that still opens a session means the link limit forced a lower rung.
    private const string LinkLimitReason = "The client's bitrate limit needs a lower quality";

    private readonly ConcurrentDictionary<string, StartedSession> _started = new();

    public async Task RecordDirectPlayAsync(
        Guid userId,
        string? deviceId,
        VideoFile file,
        string reason,
        double startSeconds
    )
    {
        try
        {
            (Ulid device, string? deviceName, string? deviceType) = await ResolveDeviceAsync(
                userId,
                deviceId
            );
            Dictionary<string, object?> fields = new()
            {
                ["media_type"] = "video",
                ["title"] = await ResolveTitleAsync(file),
                ["device_name"] = deviceName,
                ["device_type"] = deviceType,
                ["start_seconds"] = startSeconds,
            };

            await PublishAsync(
                PhaseOf(startSeconds),
                PlaybackMethod.DirectPlay,
                reason,
                userId,
                device,
                file.Id,
                fields
            );
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not log direct play of {FileId}", file.Id);
        }
    }

    public async Task RecordStartedAsync(
        string sessionId,
        Guid userId,
        string? deviceId,
        VideoFile file,
        LiveQuality quality,
        double startSeconds,
        PlaybackDecision decision
    )
    {
        try
        {
            (Ulid device, string? deviceName, string? deviceType) = await ResolveDeviceAsync(
                userId,
                deviceId
            );

            Dictionary<string, object?> fields = await StartFieldsAsync(
                sessionId,
                file,
                quality,
                startSeconds,
                (deviceName, deviceType)
            );

            await TrackStartAsync(
                sessionId,
                userId,
                device,
                file.Id,
                startSeconds,
                decision,
                fields
            );
        }
        catch (Exception ex)
        {
            logger.LogWarning(
                ex,
                "Could not log transcode start for session {SessionId}",
                sessionId
            );
        }
    }

    private async Task TrackStartAsync(
        string sessionId,
        Guid userId,
        Ulid device,
        Ulid fileId,
        double startSeconds,
        PlaybackDecision decision,
        Dictionary<string, object?> fields
    )
    {
        PlaybackMethod method = MethodOf(decision.Action);
        string reason = decision.Reason ?? LinkLimitReason;
        _started[sessionId] = new(userId, device, fileId, DateTime.UtcNow, method, reason, fields);
        await PublishAsync(PhaseOf(startSeconds), method, reason, userId, device, fileId, fields);
    }

    private async Task<Dictionary<string, object?>> StartFieldsAsync(
        string sessionId,
        VideoFile file,
        LiveQuality quality,
        double startSeconds,
        (string? Name, string? Type) device
    )
    {
        return new()
        {
            ["session_id"] = sessionId,
            ["media_type"] = "video",
            ["title"] = await ResolveTitleAsync(file),
            ["device_name"] = device.Name,
            ["device_type"] = device.Type,
            ["quality"] = quality.Label,
            ["width"] = quality.Width,
            ["height"] = quality.Height,
            ["bitrate_kbps"] = quality.BitrateKbps,
            ["codec"] = quality.Codec.ToString(),
            ["encoder"] = quality.Encoder,
            ["hardware_accelerated"] = quality.IsHardwareAccelerated,
            ["start_seconds"] = startSeconds,
        };
    }

    public async Task OnSessionEndedAsync(string sessionId)
    {
        if (!_started.TryRemove(sessionId, out StartedSession? started))
            return;

        try
        {
            Dictionary<string, object?> fields = new(started.Fields)
            {
                ["duration_seconds"] = Math.Round(
                    (DateTime.UtcNow - started.StartedAt).TotalSeconds,
                    1
                ),
            };
            await PublishAsync(
                StreamPhase.Stopped,
                started.Method,
                started.Reason,
                started.UserId,
                started.DeviceId,
                started.MediaId,
                fields
            );
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not log transcode end for session {SessionId}", sessionId);
        }
    }

    // The same Device row the connect entry points at; an unknown device gives
    // Ulid.Empty, which the activity logger stores as no device.
    private async Task<(Ulid Id, string? Name, string? Type)> ResolveDeviceAsync(
        Guid userId,
        string? deviceId
    )
    {
        if (string.IsNullOrWhiteSpace(deviceId))
            return (Ulid.Empty, null, null);

        await using MediaContext ctx = await contextFactory.CreateDbContextAsync();
        var device = await ctx
            .Devices.AsNoTracking()
            .Where(d => d.DeviceId == deviceId && d.OwnerUserId == userId)
            .Select(d => new
            {
                d.Id,
                d.Name,
                d.CustomName,
                d.Type,
            })
            .FirstOrDefaultAsync();

        return device switch
        {
            null => (Ulid.Empty, null, null),
            _ => (device.Id, device.CustomName ?? device.Name, device.Type),
        };
    }

    private async Task<string> ResolveTitleAsync(VideoFile file)
    {
        await using MediaContext ctx = await contextFactory.CreateDbContextAsync();

        string? title = null;
        if (file.MovieId is int movieId)
        {
            title = await ctx
                .Movies.AsNoTracking()
                .Where(m => m.Id == movieId)
                .Select(m => m.Title)
                .FirstOrDefaultAsync();
        }
        else if (file.EpisodeId is int episodeId)
        {
            var episode = await ctx
                .Episodes.AsNoTracking()
                .Where(e => e.Id == episodeId)
                .Select(e => new
                {
                    Show = e.Tv.Title,
                    e.SeasonNumber,
                    e.EpisodeNumber,
                })
                .FirstOrDefaultAsync();
            if (episode is not null)
                title = $"{episode.Show} S{episode.SeasonNumber:00}E{episode.EpisodeNumber:00}";
        }

        return string.IsNullOrWhiteSpace(title) switch
        {
            true => Path.GetFileNameWithoutExtension(file.Filename),
            false => title,
        };
    }

    private Task PublishAsync(
        StreamPhase phase,
        PlaybackMethod method,
        string reason,
        Guid userId,
        Ulid device,
        Ulid mediaId,
        Dictionary<string, object?> fields
    ) =>
        eventBus.PublishAsync(
            new PlaybackStreamEvent
            {
                Phase = phase,
                Method = method,
                Reason = reason,
                UserId = userId,
                DeviceId = device,
                MediaId = mediaId,
                Details = fields,
            }
        );

    private static StreamPhase PhaseOf(double startSeconds) =>
        (startSeconds > 0) switch
        {
            true => StreamPhase.Resumed,
            false => StreamPhase.Started,
        };

    // Video copied with new audio or a new container is a direct stream; new video is a transcode.
    private static PlaybackMethod MethodOf(PlaybackAction action) =>
        action switch
        {
            PlaybackAction.Remux or PlaybackAction.TranscodeAudio => PlaybackMethod.DirectStream,
            _ => PlaybackMethod.Transcode,
        };

    private sealed record StartedSession(
        Guid UserId,
        Ulid DeviceId,
        Ulid MediaId,
        DateTime StartedAt,
        PlaybackMethod Method,
        string Reason,
        Dictionary<string, object?> Fields
    );
}
