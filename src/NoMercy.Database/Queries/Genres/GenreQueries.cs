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
        return await TitlesOf(context, userId, playableOnly: true).ToListAsync(ct);
    }

    /// <summary>The genres with a playable title, by name, each with its title counts.</summary>
    public async Task<List<GenreListRow>> Listed(
        Guid userId,
        string? language,
        CancellationToken ct
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        List<GenreTitle> all = await TitlesOf(context, userId, playableOnly: false).ToListAsync(ct);
        List<GenreTitle> playable = await TitlesOf(context, userId, playableOnly: true)
            .ToListAsync(ct);
        List<GenreRow> named = await Named(
            [.. playable.Select(title => title.GenreId).Distinct()],
            language,
            ct
        );

        return [.. named.Select(genre => ListRow(genre, all, playable))];
    }

    private static GenreListRow ListRow(
        GenreRow genre,
        List<GenreTitle> all,
        List<GenreTitle> playable
    ) =>
        new(
            genre.Id,
            genre.Name,
            genre.Canonical,
            Count(all, genre.Id, MediaTypes.MovieMediaType),
            Count(all, genre.Id, MediaTypes.TvMediaType),
            Count(playable, genre.Id, MediaTypes.MovieMediaType),
            Count(playable, genre.Id, MediaTypes.TvMediaType)
        );

    private static int Count(List<GenreTitle> titles, int genreId, string kind) =>
        titles.Count(title => title.GenreId == genreId && title.Kind == kind);

    /// <summary>The genre links of the titles the user sees; only the playable ones when asked.</summary>
    internal static IQueryable<GenreTitle> TitlesOf(
        MediaContext context,
        Guid userId,
        bool playableOnly
    ) =>
        MovieTitles(
                context,
                playableOnly switch
                {
                    true => context.Movies.VisibleTo(userId).Playable(),
                    false => context.Movies.VisibleTo(userId),
                }
            )
            .Concat(
                ShowTitles(
                    context,
                    playableOnly switch
                    {
                        true => context.Tvs.VisibleTo(userId).Playable(),
                        false => context.Tvs.VisibleTo(userId),
                    }
                )
            )
            .AsNoTracking();

    private static IQueryable<GenreTitle> MovieTitles(
        MediaContext context,
        IQueryable<Movie> movies
    ) =>
        movies.Join(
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

    private static IQueryable<GenreTitle> ShowTitles(MediaContext context, IQueryable<Tv> shows) =>
        shows.Join(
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
                Canonical = genre.Name,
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

        return await TitleLists.CardsOf(context, movieIds, tvIds, language, ct);
    }
}
