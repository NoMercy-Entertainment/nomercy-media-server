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
using NoMercy.NmSystem.Domain;

namespace NoMercy.Database.Queries.VideoFiles;

public static class RecordedVideoFileQueries
{
    public static async Task<List<RecordedVideoFileRow>> ForMovieAsync(
        MediaContext context,
        int movieId
    )
    {
        return await context
            .VideoFiles.AsNoTracking()
            .Where(vf => vf.MovieId == movieId)
            .Select(vf => new RecordedVideoFileRow(vf.Share, vf.HostFolder, vf.Filename))
            .ToListAsync();
    }

    public static async Task<List<RecordedVideoFileRow>> ForShowAsync(
        MediaContext context,
        int tvId
    )
    {
        List<int> episodeIds = await EpisodeIdsAsync(context, tvId, noTracking: true);

        return await context
            .VideoFiles.AsNoTracking()
            .Where(vf => vf.EpisodeId != null && episodeIds.Contains(vf.EpisodeId.Value))
            .Select(vf => new RecordedVideoFileRow(vf.Share, vf.HostFolder, vf.Filename))
            .ToListAsync();
    }

    public static async Task<Dictionary<int, List<RecordedVideoFileRow>>> ForLibraryAsync(
        MediaContext context,
        Ulid libraryId,
        string libraryType
    )
    {
        // Flat rows, grouped in memory: SQLite has no APPLY for a grouped projection.
        List<KeyValuePair<int, RecordedVideoFileRow>> rows = libraryType switch
        {
            MediaTypes.MovieMediaType => await (
                from videoFile in context.VideoFiles.AsNoTracking().IgnoreQueryFilters()
                join movie in context.Movies on videoFile.MovieId equals (int?)movie.Id
                where movie.LibraryId == libraryId
                select new KeyValuePair<int, RecordedVideoFileRow>(
                    movie.Id,
                    new(videoFile.Share, videoFile.HostFolder, videoFile.Filename)
                )
            ).ToListAsync(),
            MediaTypes.TvMediaType or MediaTypes.AnimeMediaType => await (
                from videoFile in context.VideoFiles.AsNoTracking().IgnoreQueryFilters()
                join episode in context.Episodes on videoFile.EpisodeId equals (int?)episode.Id
                join show in context.Tvs on episode.TvId equals show.Id
                where show.LibraryId == libraryId
                select new KeyValuePair<int, RecordedVideoFileRow>(
                    show.Id,
                    new(videoFile.Share, videoFile.HostFolder, videoFile.Filename)
                )
            ).ToListAsync(),
            _ => [],
        };

        return rows.GroupBy(row => row.Key)
            .ToDictionary(group => group.Key, group => group.Select(row => row.Value).ToList());
    }

    internal static Task<List<int>> EpisodeIdsAsync(
        MediaContext context,
        int showId,
        bool noTracking
    )
    {
        IQueryable<Episode> episodes = noTracking switch
        {
            true => context.Episodes.AsNoTracking(),
            false => context.Episodes,
        };
        return episodes
            .Where(episode => episode.TvId == showId)
            .Select(episode => episode.Id)
            .ToListAsync();
    }
}
