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
using NoMercy.Database.Viewers;
using NoMercy.NmSystem.Domain;

namespace NoMercy.Database.Queries.Titles;

/// <summary>The titles one genre, anime group, collection or special holds, as card rows.</summary>
public sealed class TitleListQueries(ViewerContexts contexts)
{
    /// <summary>The playable titles of a genre, in title order.</summary>
    public async Task<List<TitleCardRow>> OfGenre(
        int genreId,
        string? language,
        CancellationToken ct
    )
    {
        await using MediaContext context = await contexts.Open(ct);
        IQueryable<int> movieIds = context
            .Set<GenreMovie>()
            .Where(link => link.GenreId == genreId)
            .Select(link => link.MovieId);
        IQueryable<int> tvIds = context
            .Set<GenreTv>()
            .Where(link => link.GenreId == genreId)
            .Select(link => link.TvId);

        return await TitleLists.PlayableByTitle(
            context.Movies.Where(movie => movieIds.Contains(movie.Id)),
            context.Tvs.Where(tv => tvIds.Contains(tv.Id)),
            language,
            ct
        );
    }

    /// <summary>The playable titles of an anime theme, demographic or season, in title order.</summary>
    public async Task<List<TitleCardRow>> OfAnimeGroup(
        AnimeGroupKind kind,
        int groupId,
        string? language,
        CancellationToken ct
    )
    {
        await using MediaContext context = await contexts.Open(ct);

        return await TitleLists.PlayableByTitle(
            context
                .MoviesOf(kind)
                .Where(link => link.GroupId == groupId)
                .Select(link => link.Movie),
            context.TvOf(kind).Where(link => link.GroupId == groupId).Select(link => link.Tv),
            language,
            ct
        );
    }

    /// <summary>The movies of a collection by release date, whether or not they can play.</summary>
    public async Task<List<TitleCardRow>> OfCollection(
        int collectionId,
        string? language,
        CancellationToken ct
    )
    {
        await using MediaContext context = await contexts.Open(ct);
        List<int> movieIds = await context
            .Set<CollectionMovie>()
            .Where(link => link.CollectionId == collectionId)
            .Select(link => link.Movie)
            .OrderBy(movie => movie.ReleaseDate)
            .ThenBy(movie => movie.Id)
            .Select(movie => movie.Id)
            .ToListAsync(ct);

        return InOrder(
            await TitleLists.CardsOf(context, movieIds, [], language, ct),
            [.. movieIds.Select(id => new TitlePick(id, null))]
        );
    }

    /// <summary>The titles of a special in its own order, movies and shows mixed; a show stands at its first episode.</summary>
    public async Task<List<TitleCardRow>> OfSpecial(
        Ulid specialId,
        string? language,
        CancellationToken ct
    )
    {
        await using MediaContext context = await contexts.Open(ct);
        List<TitlePick> items = await context
            .Set<SpecialItem>()
            .Where(item => item.SpecialId == specialId)
            .OrderBy(item => item.Order)
            .ThenBy(item => item.Id)
            .Select(item => new TitlePick(item.MovieId, (int?)item.Episode!.TvId))
            .AsNoTracking()
            .ToListAsync(ct);
        List<TitlePick> picks = [.. items.Distinct()];
        List<int> movieIds = [.. picks.Select(pick => pick.MovieId).OfType<int>()];
        List<int> tvIds = [.. picks.Select(pick => pick.TvId).OfType<int>()];

        return InOrder(await TitleLists.CardsOf(context, movieIds, tvIds, language, ct), picks);
    }

    /// <summary>One title by its id: a movie or a show, never both.</summary>
    private sealed record TitlePick(int? MovieId, int? TvId);

    private static List<TitleCardRow> InOrder(List<TitleCardRow> cards, List<TitlePick> picks) =>
        [
            .. cards.OrderBy(card =>
                picks.IndexOf(
                    (card.Kind == MediaTypes.MovieMediaType) switch
                    {
                        true => new(card.Id, null),
                        false => new(null, card.Id),
                    }
                )
            ),
        ];
}
