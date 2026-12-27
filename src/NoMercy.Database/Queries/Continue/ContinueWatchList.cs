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
using NoMercy.Database.Models.Users;
using NoMercy.Database.Queries.Shared;
using NoMercy.Database.Queries.Titles;
using NoMercy.NmSystem.Domain;

namespace NoMercy.Database.Queries.Continue;

/// <summary>The watch-list titles the viewer never played: today's continue row offers them as fresh cards.</summary>
internal static class ContinueWatchList
{
    public static async Task<List<ContinueRow>> Rows(
        MediaContext context,
        Guid userId,
        CancellationToken ct
    )
    {
        List<Listed> listed = await Unplayed(context, userId)
            .Select(item => new Listed(
                item.MovieId,
                item.TvId,
                item.CollectionId,
                item.SpecialId,
                item.CreatedAt
            ))
            .ToListAsync(ct);
        if (listed.Count == 0)
            return [];

        List<TitleCardRow> titles = await Titles(context, listed).AsNoTracking().ToListAsync(ct);
        List<ContinueRow> specials = await ContinueQueries.SpecialsOf(
            context,
            [.. listed.Where(item => item.SpecialId != null).Select(SpecialPlay)],
            ct
        );

        return [.. titles.Select(card => Fresh(card, listed)), .. specials];
    }

    private sealed record Listed(
        int? MovieId,
        int? TvId,
        int? CollectionId,
        Ulid? SpecialId,
        DateTime CreatedAt
    )
    {
        /// <summary>A card never played sorts by the day it was put on the list.</summary>
        public string Since => DateTime.SpecifyKind(CreatedAt, DateTimeKind.Utc).ToString("o");
    }

    private static (Ulid, string?) SpecialPlay(Listed item) => (item.SpecialId!.Value, item.Since);

    // A title with any progress row, hidden or not, never comes back as a fresh card.
    private static IQueryable<WatchListItem> Unplayed(MediaContext context, Guid userId) =>
        context.WatchListItems.Where(item =>
            item.UserId == userId
            && !context.UserData.Any(play =>
                play.UserId == userId
                && (
                    (item.MovieId != null && play.MovieId == item.MovieId)
                    || (item.TvId != null && play.TvId == item.TvId)
                    || (item.CollectionId != null && play.CollectionId == item.CollectionId)
                    || (item.SpecialId != null && play.SpecialId == item.SpecialId)
                )
            )
        );

    private static IQueryable<TitleCardRow> Titles(MediaContext context, List<Listed> listed)
    {
        List<int> movies = [.. listed.Select(item => item.MovieId).OfType<int>()];
        List<int> shows = [.. listed.Select(item => item.TvId).OfType<int>()];
        List<int> collections = [.. listed.Select(item => item.CollectionId).OfType<int>()];

        return context
            .Movies.Where(movie => movies.Contains(movie.Id))
            .Where(ContinueQueries.MovieCanPlay)
            .Select(ParameterSwap.Compose(CardSources.Movie, TitleCards.PlainCard))
            .Concat(
                context
                    .Tvs.Where(show => shows.Contains(show.Id))
                    .Where(ContinueQueries.ShowCanPlay)
                    .Select(ParameterSwap.Compose(CardSources.Show, TitleCards.PlainCard))
            )
            .Concat(
                context
                    .Collections.Where(collection => collections.Contains(collection.Id))
                    .Where(ContinueQueries.CollectionCanPlay)
                    .Select(ParameterSwap.Compose(CardSources.Collection, TitleCards.PlainCard))
            );
    }

    private static ContinueRow Fresh(TitleCardRow card, List<Listed> listed) =>
        new(card)
        {
            LastPlayed = listed
                .First(item =>
                    card.Id
                    == card.Kind switch
                    {
                        MediaTypes.MovieMediaType => item.MovieId,
                        MediaTypes.TvMediaType => item.TvId,
                        _ => item.CollectionId,
                    }
                )
                .Since,
        };
}
