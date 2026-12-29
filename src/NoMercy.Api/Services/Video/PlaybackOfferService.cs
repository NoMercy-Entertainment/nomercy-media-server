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
using Microsoft.Extensions.Logging;
using NoMercy.Api.DTOs.Media;
using NoMercy.Data.Repositories;
using NoMercy.Database.Models.Media;
using NoMercy.Encoder.LiveTranscode.Offers;
using NoMercy.MediaProcessing.Files.PlaybackFacts;
using NoMercy.NmSystem.Extensions;
using NoMercy.Storage;

namespace NoMercy.Api.Services.Video;

/// <summary>Finds the playback offers of library files. The caller checks that the user may open the file.</summary>
public sealed class PlaybackOfferService(
    OfferBuilder offerBuilder,
    LibraryFileLocator fileLocator,
    IVideoFileRepository videoFiles,
    AskedFileProbe askedFiles,
    ILogger<PlaybackOfferService> logger
)
{
    /// <summary>A longer list goes without offers; the player asks per item then.</summary>
    public const int LongestListWithOffers = 25;

    // An answer to /watch waits at most this long for its offers; without them it plays as before.
    private static readonly TimeSpan OfferTimeLimit = TimeSpan.FromSeconds(2);

    // Half of it goes to master playlists on a slow storage, so the offer is still built after them.
    private static readonly TimeSpan MastersTimeLimit = OfferTimeLimit / 2;

    // The players start the next item when more than this much of the latest one is watched.
    private const int FinishedPercent = 90;

    // The starting item and its successor are read first, so a slow storage costs the later ones.
    private const int HeadStartedReads = 2;
    private static readonly TimeSpan HeadStart = TimeSpan.FromMilliseconds(100);

    public async Task AddOffersAsync(
        IReadOnlyCollection<VideoPlaylistResponseDto> items,
        CancellationToken ct
    )
    {
        if (items.Count is 0 or > LongestListWithOffers)
            return;

        Ulid[] ids = [.. items.Select(item => item.VideoId)];
        int start = FindStartIndex(items);
        Dictionary<Ulid, PlaybackOffer> offers = await FindInTimeAsync(
            [.. ids[start..].Concat(ids[..start]).Distinct()],
            ct
        );
        foreach (VideoPlaylistResponseDto item in items)
            item.Offer = offers.GetValueOrDefault(item.VideoId);
    }

    /// <summary>The item that a player starts: the latest watched one, or its successor when it is done.</summary>
    private static int FindStartIndex(IReadOnlyCollection<VideoPlaylistResponseDto> items)
    {
        (int Index, VideoPlaylistResponseDto Item)[] watched =
        [
            .. items.Index().Where(entry => entry.Item.Progress is not null),
        ];
        if (watched.Length == 0)
            return 0;

        (int index, VideoPlaylistResponseDto latest) = watched.MaxBy(entry =>
            entry.Item.Progress?.Date
        );
        if (latest.Progress?.Time is not { } time)
            return 0;

        long seconds = latest.Duration.ToSeconds();
        bool isFinished = seconds > 0 && time * 100L > seconds * FinishedPercent;
        return isFinished ? Math.Min(index + 1, items.Count - 1) : index;
    }

    // The offer is an extra of the watch answer, so it never fails or holds up that answer.
    private async Task<Dictionary<Ulid, PlaybackOffer>> FindInTimeAsync(
        IReadOnlyList<Ulid> idsInPlayOrder,
        CancellationToken ct
    )
    {
        using CancellationTokenSource timeLimit = CancellationTokenSource.CreateLinkedTokenSource(
            ct
        );
        timeLimit.CancelAfter(OfferTimeLimit);
        CancellationToken limited = timeLimit.Token;
        ConcurrentDictionary<Ulid, PlaybackOffer> ready = new();
        try
        {
            // On its own thread: SQLite answers on the calling thread.
            await Task.Run(
                    () => FillAsync(idsInPlayOrder, [idsInPlayOrder[0]], ready, limited),
                    limited
                )
                .WaitAsync(limited);
        }
        catch (Exception exception) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(
                exception,
                "Not every offer for {VideoFileIds} was ready; those items play without one",
                idsInPlayOrder
            );
        }
        return new(ready.ToArray());
    }

    /// <returns>The offer of each file by its id. A file about which nothing certain can be said is left out.</returns>
    public async Task<Dictionary<Ulid, PlaybackOffer>> FindAsync(
        IReadOnlyCollection<Ulid> videoFileIds,
        CancellationToken ct
    )
    {
        ConcurrentDictionary<Ulid, PlaybackOffer> offers = new();
        await FillAsync([.. videoFileIds], videoFileIds, offers, ct);
        return new(offers.ToArray());
    }

    /// <param name="askedFileIds">Of these, a file without a version is probed now.</param>
    /// <param name="offers">Gets each offer as soon as the files of its item are read.</param>
    private async Task FillAsync(
        IReadOnlyList<Ulid> idsInPlayOrder,
        IReadOnlyCollection<Ulid> askedFileIds,
        ConcurrentDictionary<Ulid, PlaybackOffer> offers,
        CancellationToken ct
    )
    {
        List<VideoFile> files = await videoFiles.ListItemFilesAsync(idsInPlayOrder, ct);
        using CancellationTokenSource timeLimit = CancellationTokenSource.CreateLinkedTokenSource(
            ct
        );
        timeLimit.CancelAfter(MastersTimeLimit);
        List<Ulid> order = [.. idsInPlayOrder];
        Dictionary<Ulid, Task<OfferSource>> reads = [];
        // As uint, a file outside the list (-1) sorts last.
        foreach (VideoFile file in files.OrderBy(file => (uint)order.IndexOf(file.Id)))
        {
            Task<OfferSource> read = ReadFactsAsync(
                file,
                askedFileIds.Contains(file.Id),
                timeLimit.Token,
                ct
            );
            reads[file.Id] = read;
            if (reads.Count <= HeadStartedReads)
                await Task.WhenAny(read, Task.Delay(HeadStart, ct));
        }

        await Task.WhenAll(
            files
                .Where(main => order.Contains(main.Id))
                .Select(main => AddOfferAsync(main, files, reads, offers))
        );
        ct.ThrowIfCancellationRequested();
    }

    private async Task AddOfferAsync(
        VideoFile main,
        List<VideoFile> files,
        Dictionary<Ulid, Task<OfferSource>> reads,
        ConcurrentDictionary<Ulid, PlaybackOffer> offers
    )
    {
        OfferSource source = await reads[main.Id];
        OfferSource[] others = await Task.WhenAll(
            files
                .Where(other => IsOtherFileOfSameItem(main, other))
                .Select(other => reads[other.Id])
        );
        if (offerBuilder.Build(source, others) is { } offer)
            offers[main.Id] = offer;
    }

    private async Task<OfferSource> ReadFactsAsync(
        VideoFile file,
        bool isAsked,
        CancellationToken mastersLimit,
        CancellationToken ct
    )
    {
        OfferSource source = await ReadSourceAsync(file, mastersLimit);
        return isAsked ? await AddMissingFactsAsync(file, source, ct) : source;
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

    // Without a version there is no offer, so the file is read now, not by the background probe.
    private async Task<OfferSource> AddMissingFactsAsync(
        VideoFile file,
        OfferSource source,
        CancellationToken ct
    )
    {
        if (file.MetadataId is not { } metadataId || OfferVersionReader.Read(source).Count > 0)
            return source;

        ProbedFacts? facts = await askedFiles.ProbeAsync(metadataId).WaitAsync(ct);
        return facts is null
            ? source
            : source with
            {
                Videos = facts.Videos,
                Sounds = facts.Sounds,
            };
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
