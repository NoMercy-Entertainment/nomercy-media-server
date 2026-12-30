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

using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Music;

namespace NoMercy.MediaProcessing.Files.PlaybackFacts;

/// <inheritdoc />
public sealed class PlaybackFactsStore(IDbContextFactory<MediaContext> contextFactory)
    : IPlaybackFactsStore
{
    public async Task<List<UnprobedFile>> ListUnprobedAsync(CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        IQueryable<Track> tracks = TrackFactsRows.WithFile(context);
        var rows = context
            .Metadata.AsNoTracking()
            .Where(metadata =>
                context.VideoFiles.Any(file => file.MetadataId == metadata.Id)
                || tracks.Any(track => track.MetadataId == metadata.Id)
            )
            .OrderByDescending(metadata => metadata.UpdatedAt)
            .Select(metadata => new
            {
                metadata.Id,
                metadata.UpdatedAt,
                metadata.Filename,
                metadata._video,
                metadata._audio,
            })
            .AsAsyncEnumerable();

        List<UnprobedFile> unprobed = [];
        await foreach (var row in rows.WithCancellation(ct))
        {
            Metadata metadata = new()
            {
                Filename = row.Filename,
                _video = row._video,
                _audio = row._audio,
            };
            if (HasMissingFacts(metadata))
                unprobed.Add(new(row.Id, row.UpdatedAt));
        }
        return unprobed;
    }

    private static bool HasMissingFacts(Metadata metadata)
    {
        List<StoredVideo> videos = metadata.StoredVideos;
        if (!PlaybackFactsFile.IsPlaylistName(metadata.Filename))
            return !videos.Exists(video => video is { IsSourceFile: true, IsProbed: true });

        return videos.Exists(video => !video.IsProbed)
            || metadata.StoredAudios.Exists(PlaybackFactsProbe.IsUnprobedPlaylist);
    }

    public async Task<PlaybackFactsFile?> FindAsync(Ulid metadataId, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        VideoFile? file = await context
            .VideoFiles.AsNoTracking()
            .Include(videoFile => videoFile.Metadata)
            .FirstOrDefaultAsync(videoFile => videoFile.MetadataId == metadataId, ct);
        if (file is null)
            return await FindTrackFileAsync(context, metadataId, ct);
        if (file.Metadata is null || !Ulid.TryParse(file.Share, out Ulid folderId))
            return null;

        Folder? folder = await FindFolderAsync(context, folderId, ct);
        return folder is null
            ? null
            : new()
            {
                MetadataId = metadataId,
                FolderId = folder.Id,
                DriverId = folder.DriverId,
                HostFolder = file.HostFolder,
                Filename = file.Filename,
                ServedPath = file.Folder is null
                    ? null
                    : $"/{file.Share}{file.Folder}{file.Filename}",
                VideoColumn = file.Metadata._video,
                AudioColumn = file.Metadata._audio,
            };
    }

    private static async Task<PlaybackFactsFile?> FindTrackFileAsync(
        MediaContext context,
        Ulid metadataId,
        CancellationToken ct
    )
    {
        Track? track = await TrackFactsRows
            .WithFile(context)
            .Include(candidate => candidate.Metadata)
            .FirstOrDefaultAsync(candidate => candidate.MetadataId == metadataId, ct);
        if (track is null || await FindFolderAsync(context, track.FolderId, ct) is not { } folder)
            return null;

        return new()
        {
            MetadataId = metadataId,
            FolderId = folder.Id,
            DriverId = folder.DriverId,
            HostFolder = track.HostFolder!,
            Filename = track.Filename!,
            ServedPath = track.Folder is null
                ? null
                : $"/{track.FolderId}{track.Folder}{track.Filename}",
            VideoColumn = track.Metadata._video,
            AudioColumn = track.Metadata._audio,
        };
    }

    private static Task<Folder?> FindFolderAsync(
        MediaContext context,
        Ulid folderId,
        CancellationToken ct
    ) =>
        context
            .Folders.AsNoTracking()
            .FirstOrDefaultAsync(candidate => candidate.Id == folderId, ct);

    public async Task<List<Guid>> ListTracksWithoutRowAsync(CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        return await TrackFactsRows.ListWithoutRowAsync(context, ct);
    }

    public async Task LinkTracksAsync(IReadOnlyList<Guid> trackIds, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        foreach (Guid trackId in trackIds)
            await TrackFactsRows.LinkAsync(context, trackId, ct);
    }

    public async Task<bool> SaveAsync(
        PlaybackFactsFile file,
        ProbedFacts facts,
        CancellationToken ct
    )
    {
        string videos = JsonConvert.SerializeObject(facts.Videos);
        string sounds = JsonConvert.SerializeObject(facts.Sounds);
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        int saved = await context
            .Metadata.Where(metadata =>
                metadata.Id == file.MetadataId
                && metadata._video == file.VideoColumn
                && metadata._audio == file.AudioColumn
            )
            .ExecuteUpdateAsync(
                row =>
                    row.SetProperty(metadata => metadata._video, videos)
                        .SetProperty(metadata => metadata._audio, sounds),
                ct
            );
        return saved > 0;
    }
}
