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
using NoMercy.Database.Models.Music;
using NoMercy.NmSystem.Domain;

namespace NoMercy.Database.Queries.Music;

/// <summary>
/// Music search: the artists, albums and tracks whose name holds the query, only from libraries the
/// user may see, in name order, at most one search page of each. An empty query finds nothing.
/// </summary>
public sealed class MusicSearchQueries(IDbContextFactory<MediaContext> contextFactory)
{
    public async Task<List<MusicCardRow>> Artists(Guid userId, string query, CancellationToken ct)
    {
        List<MusicCardRow> artists = await Found(
            query,
            (context, needle) =>
                context
                    .Artists.Where(artist =>
                        artist.Library.LibraryUsers.Any(link => link.UserId == userId)
                    )
                    .Where(artist => MediaContext.NormalizeSearch(artist.Name).Contains(needle))
                    .Playable()
                    .OrderBy(artist => artist.Name)
                    .ThenBy(artist => artist.Id)
                    .AsCards(),
            ct
        );
        await using MediaContext covers = await contextFactory.CreateDbContextAsync(ct);

        return await ArtistCardCovers.FillAsync(covers, artists, ct);
    }

    public Task<List<MusicCardRow>> Albums(Guid userId, string query, CancellationToken ct) =>
        Found(
            query,
            (context, needle) =>
                context
                    .Albums.Where(album =>
                        album.Library.LibraryUsers.Any(link => link.UserId == userId)
                    )
                    .Where(album => MediaContext.NormalizeSearch(album.Name).Contains(needle))
                    .Playable()
                    .OrderBy(album => album.Name)
                    .ThenBy(album => album.Id)
                    .AsCards(),
            ct
        );

    public Task<List<MusicTrackRow>> Tracks(Guid userId, string query, CancellationToken ct) =>
        Found(
            query,
            (context, needle) =>
                MusicTrackRow.From(
                    context,
                    context
                        .Tracks.Where(track =>
                            track.LibraryTrack.Any(link =>
                                link.Library.LibraryUsers.Any(user => user.UserId == userId)
                            )
                        )
                        .Playable()
                        .Where(track => MediaContext.NormalizeSearch(track.Name).Contains(needle))
                        .OrderBy(track => track.Name)
                        .ThenBy(track => track.Id)
                ),
            ct
        );

    private Task<List<T>> Found<T>(
        string query,
        Func<MediaContext, string, IQueryable<T>> find,
        CancellationToken ct
    )
        where T : class =>
        SearchRun.Of(
            contextFactory,
            query,
            (context, needle) =>
                find(context, needle)
                    .Take(UiLimits.SearchResultsPerCategory)
                    .AsNoTracking()
                    .ToListAsync(ct),
            ct
        );
}
