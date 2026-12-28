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

namespace NoMercy.MediaProcessing.Files.PlaybackFacts;

/// <inheritdoc />
public sealed class PlaybackFactsStore(IDbContextFactory<MediaContext> contextFactory)
    : IPlaybackFactsStore
{
    public async Task<List<UnprobedFile>> ListUnprobedAsync(CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        var rows = context
            .Metadata.AsNoTracking()
            .Where(metadata => context.VideoFiles.Any(file => file.MetadataId == metadata.Id))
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
        if (file?.Metadata is null || !Ulid.TryParse(file.Share, out Ulid folderId))
            return null;

        Folder? folder = await context
            .Folders.AsNoTracking()
            .FirstOrDefaultAsync(candidate => candidate.Id == folderId, ct);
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
