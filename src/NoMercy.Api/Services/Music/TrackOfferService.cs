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

using Microsoft.Extensions.Logging;
using NoMercy.Data.Repositories;
using NoMercy.Database.Models.Music;
using NoMercy.Encoder.LiveTranscode.Offers;
using NoMercy.MediaProcessing.Files.PlaybackFacts;
using NoMercy.NmSystem.Extensions;

namespace NoMercy.Api.Services.Music;

/// <summary>Finds the playback offer of a track. The caller checks that the user may play it.</summary>
public sealed class TrackOfferService(
    IMusicRepository tracks,
    IPlaybackFactsStore factsStore,
    PlaybackFactsProbe factsProbe,
    PlaybackFactsSchedule schedule,
    OfferBuilder offerBuilder,
    ILogger<TrackOfferService> logger
)
{
    /// <returns>Null when nothing certain can be said about the file.</returns>
    public async Task<PlaybackOffer?> FindOfferAsync(Track track, Guid userId, CancellationToken ct)
    {
        Track? probed = HasSoundFacts(track) ? track : await ProbeNowAsync(track.Id, userId, ct);
        if (probed?.Metadata is not { } facts || probed.Filename is null)
            return null;

        int seconds = probed.Duration.ToSeconds();
        OfferSource source = new()
        {
            FileId = probed.Id.ToString(),
            Url = $"/{probed.FolderId}{probed.Folder}".EncodePath() + probed.Filename.EncodePath(),
            TracksUrl = string.Empty,
            DurationSeconds = seconds > 0 ? seconds : null,
            Videos = facts.StoredVideos,
            Sounds = facts.StoredAudios,
        };
        return offerBuilder.Build(source, []);
    }

    private static bool HasSoundFacts(Track track) =>
        track.Metadata?.StoredVideos.Exists(video =>
            video is { IsSourceFile: true, IsProbed: true }
        ) ?? false;

    private async Task<Track?> ProbeNowAsync(Guid trackId, Guid userId, CancellationToken ct)
    {
        try
        {
            // On its own thread: opening a file on a sleeping share blocks before the first await.
            await Task.Run(() => ProbeAsync(trackId, userId, ct), ct)
                .WaitAsync(schedule.AskedFileTimeout, ct);
        }
        catch (Exception exception) when (!ct.IsCancellationRequested)
        {
            // Each storage driver has its own errors; without the facts the track plays as before.
            logger.LogDebug(
                exception,
                "Track {TrackId} could not be probed for its offer",
                trackId
            );
            return null;
        }
        return await tracks.GetTrackForUserAsync(trackId, userId, ct);
    }

    private async Task ProbeAsync(Guid trackId, Guid userId, CancellationToken ct)
    {
        using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(schedule.AskedFileTimeout);
        await factsStore.LinkTracksAsync([trackId], limit.Token);
        Track? linked = await tracks.GetTrackForUserAsync(trackId, userId, limit.Token);
        if (linked?.MetadataId is not { } metadataId)
            return;
        if (await factsStore.FindAsync(metadataId, limit.Token) is not { } file)
            return;
        if (await factsProbe.ProbeAsync(file, limit.Token) is { } facts)
            await factsStore.SaveAsync(file, facts, limit.Token);
    }
}
