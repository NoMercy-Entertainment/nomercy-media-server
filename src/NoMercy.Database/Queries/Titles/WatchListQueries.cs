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
using NoMercy.NmSystem.Domain;

namespace NoMercy.Database.Queries.Titles;

/// <summary>The watch list of one user: the movies and shows added to it, the newest first.</summary>
public sealed class WatchListQueries(IDbContextFactory<MediaContext> contextFactory)
{
    /// <summary>The titles on the watch list the user can still see. Collections and specials stay out.</summary>
    public async Task<List<TitleCardRow>> Titles(
        Guid userId,
        string? language,
        CancellationToken ct
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        List<Pick> picks = await context
            .WatchListItems.Where(item => item.UserId == userId)
            .Where(item =>
                (
                    item.MovieId != null
                    && item.Movie!.Library.LibraryUsers.Any(link => link.UserId == userId)
                )
                || (
                    item.TvId != null
                    && item.Tv!.Library.LibraryUsers.Any(link => link.UserId == userId)
                )
            )
            .OrderByDescending(item => item.CreatedAt)
            .ThenBy(item => item.Id)
            .Select(item => new Pick(item.MovieId, item.TvId))
            .AsNoTracking()
            .ToListAsync(ct);

        List<TitleCardRow> cards = await TitleLists.CardsOf(
            context,
            [.. picks.Where(pick => pick.MovieId != null).Select(pick => pick.MovieId!.Value)],
            [.. picks.Where(pick => pick.TvId != null).Select(pick => pick.TvId!.Value)],
            language,
            ct
        );

        return [.. cards.OrderBy(card => picks.FindIndex(pick => Names(pick, card)))];
    }

    private static bool Names(Pick pick, TitleCardRow card) =>
        card.Kind switch
        {
            MediaTypes.MovieMediaType => pick.MovieId == card.Id,
            _ => pick.TvId == card.Id,
        };

    private sealed record Pick(int? MovieId, int? TvId);
}
