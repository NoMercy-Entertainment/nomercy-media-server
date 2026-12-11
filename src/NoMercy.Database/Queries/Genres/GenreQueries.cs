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
using NoMercy.Database.Models;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Queries.Movies;
using NoMercy.Database.Queries.Titles;
using NoMercy.Database.Queries.TvShows;
using NoMercy.NmSystem.Domain;

namespace NoMercy.Database.Queries.Genres;

/// <summary>The genres of who asks and the titles in them, as thin rows.</summary>
public sealed class GenreQueries(IDbContextFactory<MediaContext> contextFactory)
{
    /// <summary>
    /// Which playable title is in which genre, for every title <paramref name="userId"/> may see.
    /// </summary>
    public async Task<List<GenreTitle>> Titles(Guid userId, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        // A plain join per kind: SQLite cannot run the APPLY a SelectMany inside a set becomes.
        return await MovieTitles(context, userId)
            .Concat(ShowTitles(context, userId))
            .AsNoTracking()
            .ToListAsync(ct);
    }

    private static IQueryable<GenreTitle> MovieTitles(MediaContext context, Guid userId) =>
        context
            .Movies.VisibleTo(userId)
            .Playable()
            .Join(
                context.Set<GenreMovie>(),
                movie => movie.Id,
                link => link.MovieId,
                (movie, link) =>
                    new GenreTitle
                    {
                        GenreId = link.GenreId,
                        Kind = MediaTypes.MovieMediaType,
                        TitleId = movie.Id,
                    }
            );

    private static IQueryable<GenreTitle> ShowTitles(MediaContext context, Guid userId) =>
        context
            .Tvs.VisibleTo(userId)
            .Playable()
            .Join(
                context.Set<GenreTv>(),
                tv => tv.Id,
                link => link.TvId,
                (tv, link) =>
                    new GenreTitle
                    {
                        GenreId = link.GenreId,
                        Kind = MediaTypes.TvMediaType,
                        TitleId = tv.Id,
                    }
            );

    /// <summary>The genres with these ids by name, each named in <paramref name="language"/> when it has a translation.</summary>
    public async Task<List<GenreRow>> Named(
        IReadOnlyCollection<int> ids,
        string? language,
        CancellationToken ct
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context
            .Genres.Where(genre => ids.Contains(genre.Id))
            .OrderBy(genre => genre.Name)
            .ThenBy(genre => genre.Id)
            .Select(genre => new GenreRow
            {
                Id = genre.Id,
                Name = genre
                    .Translations.Where(t =>
                        t.Iso6391 == language && t.Name != null && t.Name != ""
                    )
                    .Select(t => t.Name)
                    .FirstOrDefault()
                    ?? genre.Name,
            })
            .AsNoTracking()
            .ToListAsync(ct);
    }

    /// <summary>The cards of these movies and shows, in <paramref name="language"/>.</summary>
    public async Task<List<TitleCardRow>> Cards(
        IReadOnlyCollection<int> movieIds,
        IReadOnlyCollection<int> tvIds,
        string? language,
        CancellationToken ct
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context
            .Movies.Among(movieIds)
            .AsCardRow(language)
            .Concat(context.Tvs.Among(tvIds).AsCardRow(language))
            .AsNoTracking()
            .AsSingleQuery()
            .ToListAsync(ct);
    }
}
