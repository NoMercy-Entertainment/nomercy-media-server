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
using NoMercy.Database.Models.Playlists;
using NoMercy.Database.Queries.Movies;
using NoMercy.Database.Queries.Titles;
using NoMercy.NmSystem.Domain;

namespace NoMercy.Database.Queries.Playlists;

/// <summary>The movies and shows of one list of the user, in the order of the list.</summary>
public sealed class PlaylistItemQueries(IDbContextFactory<MediaContext> contextFactory)
{
    /// <summary>Null when the list is not the user's.</summary>
    public async Task<string?> Name(Guid userId, Guid listId, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context
            .UserPlaylists.Where(list => list.Id == listId && list.UserId == userId)
            .Select(list => list.Name)
            .AsNoTracking()
            .FirstOrDefaultAsync(ct);
    }

    /// <summary>Empty when the list is not the user's, and for an item in a library the user cannot see.</summary>
    public async Task<List<TitleCardRow>> Titles(
        Guid userId,
        Guid listId,
        string? language,
        CancellationToken ct
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        bool owns = await context.UserPlaylists.AnyAsync(
            list => list.Id == listId && list.UserId == userId,
            ct
        );
        if (!owns)
            return [];

        List<ListPick> picks = await context
            .PlaylistItems.Where(item => item.UserPlaylistId == listId)
            .OrderBy(item => item.Order)
            .ThenBy(item => item.Id)
            .Select(item => new ListPick(item.Kind, item.MovieId, item.TvId))
            .AsNoTracking()
            .ToListAsync(ct);
        List<TitleCardRow> cards = await VisibleCards(context, userId, picks, language, ct);

        return
        [
            .. picks
                .Select(pick => cards.FirstOrDefault(card => pick.Is(card)))
                .OfType<TitleCardRow>(),
        ];
    }

    private static async Task<List<TitleCardRow>> VisibleCards(
        MediaContext context,
        Guid userId,
        List<ListPick> picks,
        string? language,
        CancellationToken ct
    )
    {
        List<int> movieIds = [.. picks.Select(pick => pick.MovieId).OfType<int>()];
        List<int> tvIds = [.. picks.Select(pick => pick.TvId).OfType<int>()];

        return await TitleLists.CardsOf(
            context,
            await context
                .Movies.VisibleTo(userId)
                .Among(movieIds)
                .Select(movie => movie.Id)
                .ToListAsync(ct),
            await context
                .Tvs.VisibleTo(userId)
                .Where(tv => tvIds.Contains(tv.Id))
                .Select(tv => tv.Id)
                .ToListAsync(ct),
            language,
            ct
        );
    }

    private sealed record ListPick(PlaylistItemKind Kind, int? MovieId, int? TvId)
    {
        public bool Is(TitleCardRow card) =>
            Kind switch
            {
                PlaylistItemKind.Movie => card.Kind == MediaTypes.MovieMediaType && card.Id == MovieId,
                PlaylistItemKind.Tv => card.Kind == MediaTypes.TvMediaType && card.Id == TvId,
                _ => false,
            };
    }
}
