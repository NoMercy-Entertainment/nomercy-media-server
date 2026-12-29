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
using NoMercy.Api.DTOs.Media;
using NoMercy.Data.Repositories;
using NoMercy.Database.Models.Media;
using NoMercy.Encoder.LiveTranscode.Offers;
using NoMercy.NmSystem.Extensions;
using NoMercy.Storage;

namespace NoMercy.Api.Services.Video;

/// <summary>Finds the playback offers of library files. The caller checks that the user may open the file.</summary>
public sealed class PlaybackOfferService(
    OfferBuilder offerBuilder,
    LibraryFileLocator fileLocator,
    IOfferFileRepository offerFiles,
    ILogger<PlaybackOfferService> logger
)
{
    /// <summary>A longer list goes without offers; the player asks per item then.</summary>
    public const int LongestListWithOffers = 25;

    // An answer to /watch waits at most this long for its offers; without them it plays as before.
    private static readonly TimeSpan OfferTimeLimit = TimeSpan.FromSeconds(2);

    // Half of it goes to master playlists on a slow storage, so the offer is still built after them.
    private static readonly TimeSpan MastersTimeLimit = OfferTimeLimit / 2;

    public async Task AddOffersAsync(
        IReadOnlyCollection<VideoPlaylistResponseDto> items,
        CancellationToken ct
    )
    {
        if (items.Count is 0 or > LongestListWithOffers)
            return;

        Dictionary<Ulid, PlaybackOffer> offers = await FindInTimeAsync(
            [.. items.Select(item => item.VideoId).Distinct()],
            ct
        );
        foreach (VideoPlaylistResponseDto item in items)
            item.Offer = offers.GetValueOrDefault(item.VideoId);
    }

    // The offer is an extra of the watch answer, so it never fails or holds up that answer.
    private async Task<Dictionary<Ulid, PlaybackOffer>> FindInTimeAsync(
        IReadOnlyCollection<Ulid> videoFileIds,
        CancellationToken ct
    )
    {
        using CancellationTokenSource timeLimit = CancellationTokenSource.CreateLinkedTokenSource(
            ct
        );
        timeLimit.CancelAfter(OfferTimeLimit);
        CancellationToken limited = timeLimit.Token;
        try
        {
            // On its own thread: SQLite answers on the calling thread.
            return await Task.Run(() => FindAsync(videoFileIds, limited), limited)
                .WaitAsync(limited);
        }
        catch (Exception exception) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(
                exception,
                "No offers for {VideoFileIds}; the items play without them",
                videoFileIds
            );
            return [];
        }
    }

    /// <returns>The offer of each file by its id. A file about which nothing certain can be said is left out.</returns>
    public async Task<Dictionary<Ulid, PlaybackOffer>> FindAsync(
        IReadOnlyCollection<Ulid> videoFileIds,
        CancellationToken ct
    )
    {
        List<VideoFile> files = await offerFiles.ListItemFilesAsync(videoFileIds, ct);
        using CancellationTokenSource timeLimit = CancellationTokenSource.CreateLinkedTokenSource(
            ct
        );
        timeLimit.CancelAfter(MastersTimeLimit);
        OfferSource[] sources = await Task.WhenAll(
            files.Select(file => ReadSourceAsync(file, timeLimit.Token))
        );
        ct.ThrowIfCancellationRequested();

        Dictionary<Ulid, PlaybackOffer> offers = [];
        foreach ((VideoFile main, OfferSource source) in files.Zip(sources))
        {
            if (!videoFileIds.Contains(main.Id))
                continue;

            OfferSource[] others =
            [
                .. files
                    .Zip(sources)
                    .Where(other => IsOtherFileOfSameItem(main, other.First))
                    .Select(other => other.Second),
            ];
            if (offerBuilder.Build(source, others) is { } offer)
                offers[main.Id] = offer;
        }
        return offers;
    }

    private static bool IsOtherFileOfSameItem(VideoFile main, VideoFile other)
    {
        if (other.Id == main.Id)
            return false;

        return main.EpisodeId is null
            ? main.MovieId is not null && other.MovieId == main.MovieId
            : other.EpisodeId == main.EpisodeId;
    }

    private async Task<OfferSource> ReadSourceAsync(VideoFile file, CancellationToken timeLimit)
    {
        int seconds = file.Duration.ToSeconds();
        OfferSource source = new()
        {
            FileId = file.Id.ToString(),
            Url = VideoPlaylistResponseDto.MakeFileUrl(file),
            TracksUrl = $"/api/v1/streaming/offers/files/{file.Id}/tracks",
            DurationSeconds = seconds > 0 ? seconds : null,
            Videos = file.Metadata?.StoredVideos ?? [],
            Sounds = file.Metadata?.StoredAudios ?? [],
        };
        return source.NeedsMaster
            ? source with
            {
                MasterText = await TryReadMasterAsync(file, timeLimit),
            }
            : source;
    }

    private async Task<string?> TryReadMasterAsync(VideoFile file, CancellationToken timeLimit)
    {
        try
        {
            // On its own thread: opening a file on a sleeping share blocks before the first await.
            return await Task.Run(
                    async () =>
                    {
                        (IStorage storage, string path) = fileLocator.Locate(file);
                        return await storage.ReadAllTextAsync(path, timeLimit);
                    },
                    timeLimit
                )
                .WaitAsync(timeLimit);
        }
        catch (Exception exception)
        {
            // Each storage driver has its own errors; without the master the item plays as it does today.
            logger.LogDebug(
                exception,
                "The master playlist of {VideoFileId} could not be read for its offer",
                file.Id
            );
            return null;
        }
    }
}
