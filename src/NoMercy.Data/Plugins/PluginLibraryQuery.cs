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
using NoMercy.Database;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.TvShows;
using NoMercy.PluginSdk.Abstractions;

namespace NoMercy.Data.Plugins;

/// <summary>
/// The library, translated for plugins.
/// <para>
/// This class is the reason plugins do not get the EF context. Every method
/// projects into a DTO owned by the plugin contract, so the schema underneath
/// stays free to change: a migration that renames a column is a change here and
/// nowhere else, instead of a break for every installed plugin. That is the
/// "never break a self-hosted user" rule reaching the plugin surface.
/// </para>
/// <para>Read-only throughout, and every query is <c>AsNoTracking</c>.</para>
/// </summary>
public class PluginLibraryQuery(
    IDbContextFactory<MediaContext> contextFactory,
    IPluginLibraryProjection libraries
) : IPluginLibraryQuery
{
    public async Task<IReadOnlyList<PluginLibrary>> GetLibrariesAsync(
        CancellationToken ct = default
    ) => await libraries.GetLibrariesAsync(ct);

    public async Task<IReadOnlyList<PluginLibraryShow>> GetShowsAsync(
        string? libraryId = null,
        CancellationToken ct = default
    )
    {
        if (!PluginLibraryFilter.TryRead(libraryId, out Ulid? library))
            return [];

        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        IQueryable<Tv> shows = context.Tvs.AsNoTracking();

        if (library is { } only)
            shows = shows.Where(show => show.LibraryId == only);

        // The link for the show's own library says why it is there (one row at
        // most: the link's key is library and show). A correlated scalar
        // subquery, so SQLite needs no APPLY.
        return await shows
            .Select(show => new PluginLibraryShow(
                show.Id,
                show.Title,
                show.FirstAirDate == null ? null : show.FirstAirDate!.Value.Year,
                show.LibraryId.ToString(),
                show.Folder,
                show.NumberOfEpisodes,
                show.HaveEpisodes ?? 0
            )
            {
                AddedBy = context
                    .LibraryTv.Where(link =>
                        link.TvId == show.Id && link.LibraryId == show.LibraryId
                    )
                    .Select(link => link.AddedBy)
                    .FirstOrDefault(),
            })
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<PluginLibraryMovie>> GetMoviesAsync(
        string? libraryId = null,
        CancellationToken ct = default
    )
    {
        if (!PluginLibraryFilter.TryRead(libraryId, out Ulid? library))
            return [];

        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        IQueryable<Movie> movies = context.Movies.AsNoTracking();

        if (library is { } only)
            movies = movies.Where(movie => movie.LibraryId == only);

        return await movies
            .Select(movie => new PluginLibraryMovie(
                movie.Id,
                movie.Title,
                movie.ReleaseDate == null ? null : movie.ReleaseDate!.Value.Year,
                movie.LibraryId.ToString(),
                movie.Folder,
                movie.VideoFiles.Any()
            )
            {
                ReleaseDate = movie.ReleaseDate,
            })
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<PluginLibraryEpisode>> GetEpisodesAsync(
        int showId,
        CancellationToken ct = default
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        // Every episode, including the ones with no file. A plugin working out
        // what is missing is looking for exactly those, so omitting them would
        // make the contract useless for its main purpose.
        return await context
            .Episodes.AsNoTracking()
            .Where(episode => episode.TvId == showId)
            .OrderBy(episode => episode.SeasonNumber)
            .ThenBy(episode => episode.EpisodeNumber)
            .Select(episode => new PluginLibraryEpisode(
                episode.TvId,
                episode.SeasonNumber,
                episode.EpisodeNumber,
                episode.Title,
                episode.AirDate,
                episode.VideoFiles.Any()
            )
            {
                Id = episode.Id,
            })
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<PluginLibraryFile>> GetShowFilesAsync(
        int showId,
        CancellationToken ct = default
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        // Flat projection then shape in memory: a GroupBy/First projection is
        // the SQLite APPLY trap this codebase avoids everywhere else.
        var rows = await context
            .VideoFiles.AsNoTracking()
            .Where(file => file.Episode != null && file.Episode.TvId == showId)
            .Select(file => new
            {
                file.Filename,
                file.HostFolder,
                file.Quality,
                SeasonNumber = file.Episode!.SeasonNumber,
                EpisodeNumber = file.Episode!.EpisodeNumber,
            })
            .ToListAsync(ct);

        return rows.Select(row => new PluginLibraryFile(
                showId,
                row.SeasonNumber,
                row.EpisodeNumber,
                FullPath(row.HostFolder, row.Filename),
                row.Quality
            ))
            .ToList();
    }

    public async Task<IReadOnlyList<PluginLibraryMovieFile>> GetMovieFilesAsync(
        int movieId,
        CancellationToken ct = default
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        var rows = await context
            .VideoFiles.AsNoTracking()
            .Where(file => file.MovieId == movieId)
            .Select(file => new
            {
                file.Filename,
                file.HostFolder,
                file.Quality,
            })
            .ToListAsync(ct);

        return
        [
            .. rows.Select(row => new PluginLibraryMovieFile(
                movieId,
                FullPath(row.HostFolder, row.Filename),
                row.Quality
            )),
        ];
    }

    // HostFolder already ends in the title's own folder, which VideoFile.Folder repeats.
    private static string FullPath(string hostFolder, string filename) =>
        $"{hostFolder.TrimEnd('/')}/{filename.TrimStart('/')}";
}
