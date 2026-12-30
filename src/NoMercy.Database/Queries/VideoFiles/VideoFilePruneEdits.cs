// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using Microsoft.EntityFrameworkCore;

namespace NoMercy.Database.Queries.VideoFiles;

public static class VideoFilePruneEdits
{
    private readonly record struct Candidate(
        Ulid Id,
        string Share,
        string HostFolder,
        string Filename,
        Ulid? MetadataId
    );

    public static Task<int> DeleteMovieFilesAsync(MediaContext context, int movieId) =>
        DeleteSelectedFilesAsync(
            context,
            context.VideoFiles.Where(file => file.MovieId == movieId)
        );

    public static async Task<int> DeleteShowFilesAsync(MediaContext context, int showId)
    {
        List<int> episodeIds = await RecordedVideoFileQueries.EpisodeIdsAsync(
            context,
            showId,
            noTracking: false
        );
        return await DeleteSelectedFilesAsync(context, FilesOfEpisodes(context, episodeIds));
    }

    private static async Task<int> DeleteSelectedFilesAsync(
        MediaContext context,
        IQueryable<VideoFile> selected
    )
    {
        List<Ulid> metadataIds = await selected
            .Where(file => file.MetadataId != null)
            .Select(file => EF.Property<Ulid>(file, nameof(VideoFile.MetadataId)))
            .ToListAsync();
        int removed = await selected.ExecuteDeleteAsync();
        await DeleteMetadataAsync(context, metadataIds);
        return removed;
    }

    public static async Task DeleteStaleMovieFilesAsync(
        MediaContext context,
        int movieId,
        List<string> eligibleShares,
        StoredVideoPaths stored
    )
    {
        if (eligibleShares.Count == 0)
            return;

        List<Candidate> candidates = await FetchCandidatesAsync(
            context.VideoFiles.Where(file =>
                file.MovieId == movieId && eligibleShares.Contains(file.Share)
            )
        );
        await DeleteMissingAsync(context, candidates, stored);
    }

    public static async Task DeleteStaleShowFilesAsync(
        MediaContext context,
        int showId,
        List<string> eligibleShares,
        StoredVideoPaths stored
    )
    {
        if (eligibleShares.Count == 0)
            return;

        List<int> episodeIds = await RecordedVideoFileQueries.EpisodeIdsAsync(
            context,
            showId,
            noTracking: false
        );
        List<Candidate> candidates = await FetchCandidatesAsync(
            FilesOfEpisodes(context, episodeIds).Where(file => eligibleShares.Contains(file.Share))
        );
        await DeleteMissingAsync(context, candidates, stored);
    }

    public static async Task<int> DeleteSupersededFilesAsync(
        MediaContext context,
        int id,
        bool isMovie,
        StoredVideoPaths stored
    )
    {
        if (stored.IsEmpty())
            return 0;

        IQueryable<VideoFile> files = isMovie switch
        {
            true => context.VideoFiles.Where(file => file.MovieId == id),
            false => context.VideoFiles.Where(file => file.EpisodeId == id),
        };
        List<Candidate> candidates = await FetchCandidatesAsync(files);
        HashSet<(string Share, string HostFolder)> folders = stored.GetFolders();
        List<Candidate> inStoredFolders =
        [
            .. candidates.Where(row => folders.Contains((row.Share, row.HostFolder))),
        ];
        return await DeleteMissingAsync(context, inStoredFolders, stored);
    }

    private static IQueryable<VideoFile> FilesOfEpisodes(MediaContext context, List<int> ids) =>
        context.VideoFiles.Where(file =>
            file.EpisodeId != null && ids.Contains(file.EpisodeId.Value)
        );

    private static Task<List<Candidate>> FetchCandidatesAsync(IQueryable<VideoFile> files) =>
        files
            .Select(file => new Candidate(
                file.Id,
                file.Share,
                file.HostFolder,
                file.Filename,
                file.MetadataId
            ))
            .ToListAsync();

    private static async Task<int> DeleteMissingAsync(
        MediaContext context,
        List<Candidate> candidates,
        StoredVideoPaths stored
    )
    {
        List<Candidate> missing =
        [
            .. candidates.Where(row =>
                !stored.Contains(new(row.Share, row.HostFolder, row.Filename))
            ),
        ];
        if (missing.Count == 0)
            return 0;

        List<Ulid> ids = [.. missing.Select(row => row.Id)];
        List<Ulid> metadataIds = [.. missing.Select(row => row.MetadataId).OfType<Ulid>()];
        await context.VideoFiles.Where(file => ids.Contains(file.Id)).ExecuteDeleteAsync();
        await DeleteMetadataAsync(context, metadataIds);
        return ids.Count;
    }

    private static async Task DeleteMetadataAsync(MediaContext context, List<Ulid> ids)
    {
        if (ids.Count > 0)
            await context.Metadata.Where(row => ids.Contains(row.Id)).ExecuteDeleteAsync();
    }
}
