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
using NoMercy.Database.Queries.Movies;
using NoMercy.Database.Queries.Shared;
using NoMercy.Database.Queries.Titles;
using NoMercy.Database.Queries.TvShows;
using NoMercy.NmSystem.Domain;

namespace NoMercy.Database.Queries.Overview;

/// <summary>One card of the rows after the libraries: a liked title, a list, a collection or a special.</summary>
public sealed record OverviewCardRow : CardFace
{
    public const string PlaylistKind = "playlist";

    public required string Kind { get; init; }

    // Raw ids, so the database builds the whole row: a movie, show or collection; a special; a list.
    public int? TitleId { get; init; }
    public Ulid? SpecialId { get; init; }
    public Guid? ListId { get; init; }
    public string Id => TitleId?.ToString() ?? SpecialId?.ToString() ?? ListId?.ToString() ?? "";
}

/// <summary>The library overview reads beside the library rows, each one composed query of scalar rows.</summary>
public sealed class OverviewQueries(IDbContextFactory<MediaContext> contextFactory)
{
    /// <summary>One random playable movie and one random playable show <paramref name="userId"/> may see.</summary>
    public async Task<List<TitleCardRow>> RandomTitles(
        Guid userId,
        string? language,
        CancellationToken ct
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        List<TitleCardRow> picks = await context
            .Movies.VisibleTo(userId)
            .Playable()
            .InPickOrder(movie => movie.Id)
            .Take(1)
            .AsCardRow(language)
            .Concat(
                context
                    .Tvs.VisibleTo(userId)
                    .Playable()
                    .InPickOrder(tv => tv.Id)
                    .Take(1)
                    .AsCardRow(language)
            )
            .AsNoTracking()
            .AsSingleQuery()
            .ToListAsync(ct);

        // The show first, as today's libraries route lists them: one test seed then picks the same card.
        return [.. picks.OrderBy(pick => pick.Kind == MediaTypes.MovieMediaType)];
    }

    /// <summary>The liked movies, shows, collections and specials that can play, in no order.</summary>
    public async Task<List<OverviewCardRow>> Favorites(
        Guid userId,
        string? language,
        CancellationToken ct
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        // A special has another kind of id than a title, so it cannot join the same set: two queries.
        List<OverviewCardRow> titles = await Read(
            context
                .LikedMovies(userId)
                .AsCardRow(language)
                .AsOverviewCards()
                .Concat(context.LikedShows(userId).AsCardRow(language).AsOverviewCards())
                .Concat(
                    context
                        .Collections.Where(collection =>
                            collection.CollectionUser.Any(like => like.UserId == userId)
                        )
                        .Playable()
                        .AsCards(language)
                ),
            ct
        );
        List<OverviewCardRow> specials = await Read(
            context
                .Specials.Where(special => special.SpecialUser.Any(like => like.UserId == userId))
                .Playable()
                .AsCards(OverviewBricks.HasAnyFile),
            ct
        );

        return [.. titles, .. specials];
    }

    /// <summary>The lists of <paramref name="userId"/>, each with its item count.</summary>
    public async Task<List<OverviewCardRow>> Playlists(Guid userId, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await Read(
            context
                .UserPlaylists.Where(list => list.UserId == userId)
                .Select(list => new OverviewCardRow
                {
                    Kind = OverviewCardRow.PlaylistKind,
                    ListId = list.Id,
                    Title = list.Name,
                    Poster = list.Cover,
                    HaveItems = context.PlaylistItems.Count(item => item.UserPlaylistId == list.Id),
                    NumberOfItems = context.PlaylistItems.Count(item =>
                        item.UserPlaylistId == list.Id
                    ),
                }),
            ct
        );
    }

    /// <summary>The first <paramref name="count"/> collections with a playable movie, by title.</summary>
    public Task<List<OverviewCardRow>> Collections(
        Guid userId,
        string? language,
        int count,
        CancellationToken ct
    ) => Collections(userId, language, 0, count, ct);

    /// <summary>The collections of the part that starts after <paramref name="skip"/> of them.</summary>
    public async Task<List<OverviewCardRow>> Collections(
        Guid userId,
        string? language,
        int skip,
        int count,
        CancellationToken ct
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await Read(
            context
                .Collections.VisibleTo(userId)
                .Playable()
                .OrderBy(collection => collection.TitleSort)
                .ThenBy(collection => collection.Id)
                .Skip(skip)
                .Take(count)
                .AsCards(language),
            ct
        );
    }

    /// <summary>The first <paramref name="count"/> specials with a playable item, in the owner's order.</summary>
    public Task<List<OverviewCardRow>> Specials(int count, CancellationToken ct) =>
        Specials(0, count, ct);

    /// <summary>The specials of the part that starts after <paramref name="skip"/> of them.</summary>
    public async Task<List<OverviewCardRow>> Specials(int skip, int count, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await Read(
            context
                .Specials.Playable()
                .OrderBy(special => special.Order)
                .ThenBy(special => special.TitleSort)
                .ThenBy(special => special.Id)
                .Skip(skip)
                .Take(count)
                .AsCards(OverviewBricks.HasPlacedFile),
            ct
        );
    }

    /// <summary>The card of one special, whether or not it holds an item; null when there is no such special.</summary>
    public async Task<OverviewCardRow?> SpecialCard(Ulid id, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context
            .Specials.Where(special => special.Id == id)
            .AsCards(OverviewBricks.HasPlacedFile)
            .AsNoTracking()
            .AsSingleQuery()
            .FirstOrDefaultAsync(ct);
    }

    // One command: scalar rows only, so a list of cards never multiplies in SQL.
    private static Task<List<OverviewCardRow>> Read(
        IQueryable<OverviewCardRow> cards,
        CancellationToken ct
    ) => cards.AsNoTracking().AsSingleQuery().ToListAsync(ct);
}
