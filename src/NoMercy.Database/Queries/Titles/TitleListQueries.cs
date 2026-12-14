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
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Queries.Anime;
using NoMercy.NmSystem.Domain;

namespace NoMercy.Database.Queries.Titles;

/// <summary>The titles one genre, anime group, collection or special holds, as card rows.</summary>
public sealed class TitleListQueries(IDbContextFactory<MediaContext> contextFactory)
{
    /// <summary>The playable titles of a genre, in title order.</summary>
    public async Task<List<TitleCardRow>> OfGenre(
        Guid userId,
        int genreId,
        string? language,
        CancellationToken ct
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        IQueryable<int> movieIds = context
            .Set<GenreMovie>()
            .Where(link => link.GenreId == genreId)
            .Select(link => link.MovieId);
        IQueryable<int> tvIds = context
            .Set<GenreTv>()
            .Where(link => link.GenreId == genreId)
            .Select(link => link.TvId);

        return await TitleLists.PlayableByTitle(
            context.Movies.VisibleTo(userId).Where(movie => movieIds.Contains(movie.Id)),
            context.Tvs.VisibleTo(userId).Where(tv => tvIds.Contains(tv.Id)),
            language,
            ct
        );
    }

    /// <summary>The playable titles of an anime theme, demographic or season, in title order.</summary>
    public async Task<List<TitleCardRow>> OfAnimeGroup(
        Guid userId,
        AnimeGroupKind kind,
        int groupId,
        string? language,
        CancellationToken ct
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await TitleLists.PlayableByTitle(
            context
                .MoviesOf(kind)
                .SeenBy(userId)
                .Where(link => link.GroupId == groupId)
                .Select(link => link.Movie),
            context
                .TvOf(kind)
                .SeenBy(userId)
                .Where(link => link.GroupId == groupId)
                .Select(link => link.Tv),
            language,
            ct
        );
    }

    /// <summary>The movies of a collection by release date, whether or not they can play.</summary>
    public async Task<List<TitleCardRow>> OfCollection(
        Guid userId,
        int collectionId,
        string? language,
        CancellationToken ct
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        List<int> movieIds = await context
            .Set<CollectionMovie>()
            .Where(link => link.CollectionId == collectionId)
            .Select(link => link.Movie)
            .VisibleTo(userId)
            .OrderBy(movie => movie.ReleaseDate)
            .ThenBy(movie => movie.Id)
            .Select(movie => movie.Id)
            .ToListAsync(ct);

        return InOrder(await TitleLists.CardsOf(context, movieIds, [], language, ct), movieIds, []);
    }

    /// <summary>The titles of a special: its movies, then its shows, each in the order of its items.</summary>
    public async Task<List<TitleCardRow>> OfSpecial(
        Ulid specialId,
        string? language,
        CancellationToken ct
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        List<SpecialPick> items = await context
            .Set<SpecialItem>()
            .Where(item => item.SpecialId == specialId)
            .OrderBy(item => item.Order)
            .ThenBy(item => item.Id)
            .Select(item => new SpecialPick(item.MovieId, (int?)item.Episode!.TvId))
            .AsNoTracking()
            .ToListAsync(ct);
        List<int> movieIds =
        [
            .. items.Select(pick => pick.MovieId).OfType<int>().Distinct().Order(),
        ];
        List<int> tvIds = [.. items.Select(pick => pick.TvId).OfType<int>().Distinct().Order()];

        return InOrder(
            await TitleLists.CardsOf(context, movieIds, tvIds, language, ct),
            movieIds,
            tvIds
        );
    }

    private sealed record SpecialPick(int? MovieId, int? TvId);

    private static List<TitleCardRow> InOrder(
        List<TitleCardRow> cards,
        List<int> movieIds,
        List<int> tvIds
    ) =>
        [
            .. cards.OrderBy(card =>
                (card.Kind == MediaTypes.MovieMediaType) switch
                {
                    true => movieIds.IndexOf(card.Id),
                    false => movieIds.Count + tvIds.IndexOf(card.Id),
                }
            ),
        ];
}
