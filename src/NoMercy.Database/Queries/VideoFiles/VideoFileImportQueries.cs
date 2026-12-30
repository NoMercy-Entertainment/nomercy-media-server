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
using NoMercy.NmSystem.Extensions;

namespace NoMercy.Database.Queries.VideoFiles;

public static class VideoFileImportQueries
{
    public static Task<Episode?> FindTrackedEpisodeAsync(
        MediaContext context,
        int? showId,
        int? season,
        int? number
    ) =>
        context
            .Episodes.Where(episode => episode.TvId == showId)
            .Where(episode => episode.SeasonNumber == season)
            .Where(episode => episode.EpisodeNumber == number)
            .FirstOrDefaultAsync();

    public static Task<Episode?> FindTrackedEpisodeByIdAsync(MediaContext context, int id) =>
        context.Episodes.FirstOrDefaultAsync(episode => episode.Id == id);

    public static Task<List<VideoFile>> FindTrackedWithMetadataAsync(
        MediaContext context,
        string folder,
        CancellationToken ct
    ) =>
        context
            .VideoFiles.Include(file => file.Metadata)
            .Where(file => file.HostFolder == folder)
            .ToListAsync(ct);

    public static async Task<(Movie? Movie, Tv? Show, string Type)> ResolveMediaTypeAsync(
        MediaContext context,
        int id,
        Library library
    ) =>
        library.Type switch
        {
            MediaTypes.MovieMediaType => (
                await context
                    .Movies.IgnoreQueryFilters()
                    .FirstOrDefaultAsync(movie => movie.Id == id),
                null,
                library.Type
            ),
            MediaTypes.TvMediaType or MediaTypes.AnimeMediaType => (
                null,
                await FindShowOrEpisodeParentAsync(context, id),
                library.Type
            ),
            _ => (null, null, ""),
        };

    private static async Task<Tv?> FindShowOrEpisodeParentAsync(MediaContext context, int id)
    {
        Tv? show = await context.Tvs.FirstOrDefaultAsync(candidate => candidate.Id == id);
        if (show is not null)
            return show;

        Episode? episode = await FindTrackedEpisodeByIdAsync(context, id);
        if (episode is null)
            return null;

        return await context.Tvs.FirstOrDefaultAsync(candidate => candidate.Id == episode.TvId);
    }

    public static async Task<List<string>> GetOtherKnownTitlesAsync(
        MediaContext context,
        int mediaId,
        bool isMovie
    )
    {
        IQueryable<AlternativeTitle> alternatives = context.AlternativeTitles.AsNoTracking();
        IQueryable<Translation> translations = context.Translations.AsNoTracking();
        List<string?> titles = await AlternativeTitlesOf(alternatives, mediaId, isMovie)
            .Select(title => title.Title)
            .ToListAsync();
        titles.AddRange(
            await TranslationsOf(translations, mediaId, isMovie)
                .Select(row => row.Title)
                .ToListAsync()
        );

        if (isMovie)
            titles.AddRange(
                await context
                    .Movies.AsNoTracking()
                    .IgnoreQueryFilters()
                    .Where(movie => movie.Id == mediaId)
                    .Select(movie => movie.OriginalTitle)
                    .ToListAsync()
            );

        return
        [
            .. titles.OfType<string>().Where(title => !string.IsNullOrWhiteSpace(title)).Distinct(),
        ];
    }

    private static IQueryable<AlternativeTitle> AlternativeTitlesOf(
        IQueryable<AlternativeTitle> titles,
        int id,
        bool movie
    ) =>
        movie switch
        {
            true => titles.Where(title => title.MovieId == id),
            false => titles.Where(title => title.TvId == id),
        };

    private static IQueryable<Translation> TranslationsOf(
        IQueryable<Translation> rows,
        int id,
        bool movie
    ) =>
        movie switch
        {
            true => rows.Where(row => row.MovieId == id),
            false => rows.Where(row => row.TvId == id),
        };

    public static async Task<bool> IsFolderOfAnotherTitleAsync(
        MediaContext context,
        int mediaId,
        bool isMovie,
        string folderName
    )
    {
        List<string?> folders = isMovie switch
        {
            true => await context
                .Movies.AsNoTracking()
                .IgnoreQueryFilters()
                .Where(movie => movie.Id != mediaId)
                .Select(movie => movie.Folder)
                .ToListAsync(),
            false => await context
                .Tvs.AsNoTracking()
                .IgnoreQueryFilters()
                .Where(show => show.Id != mediaId)
                .Select(show => show.Folder)
                .ToListAsync(),
        };

        string key = folderName.Replace("/", "").NormalizeForComparison();
        return folders.Any(folder =>
            folder is not null && folder.Replace("/", "").NormalizeForComparison() == key
        );
    }

    public static async Task<int> UpdateTitleFolderAsync(
        MediaContext context,
        int mediaId,
        bool isMovie,
        string folder
    )
    {
        return isMovie switch
        {
            true => await context
                .Movies.IgnoreQueryFilters()
                .Where(movie => movie.Id == mediaId)
                .ExecuteUpdateAsync(setters => setters.SetProperty(movie => movie.Folder, folder)),
            false => await context
                .Tvs.IgnoreQueryFilters()
                .Where(show => show.Id == mediaId)
                .ExecuteUpdateAsync(setters => setters.SetProperty(show => show.Folder, folder)),
        };
    }

    public static Task<List<VideoFile>> SearchVideoFilesAsync(
        MediaContext context,
        string? query,
        int limit,
        CancellationToken ct = default
    )
    {
        IQueryable<VideoFile> baseQuery = context
            .VideoFiles.AsNoTracking()
            .Include(file => file.Movie)
            .Include(file => EF.Property<Episode>(file, nameof(VideoFile.Episode)))
                .ThenInclude(episode => episode.Tv);

        IQueryable<VideoFile> filtered = string.IsNullOrEmpty(query) switch
        {
            true => baseQuery,
            false => baseQuery.Where(file =>
                EF.Functions.Like(file.Filename, $"%{query}%")
                || (file.Movie != null && EF.Functions.Like(file.Movie.Title, $"%{query}%"))
                || (
                    file.Episode != null
                    && EF.Functions.Like(
                        EF.Property<string>(file.Episode, nameof(Episode.Title)),
                        $"%{query}%"
                    )
                )
                || (
                    file.Episode != null
                    && file.Episode.Tv != null
                    && EF.Functions.Like(file.Episode.Tv.Title, $"%{query}%")
                )
            ),
        };

        return filtered.OrderByDescending(file => file.UpdatedAt).Take(limit).ToListAsync(ct);
    }
}
