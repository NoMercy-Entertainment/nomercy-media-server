// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;

namespace NoMercy.Database.Queries.Music;

public static class TrackExportQueries
{
    public static IQueryable<LibraryTrack> Page(
        MediaContext context,
        Ulid? library,
        int skip,
        int take
    ) => PlayableLinks(context, library).OrderBy(link => link.TrackId).Skip(skip).Take(take);

    public static Task<List<TResult>> ReadAsync<TResult>(
        IQueryable<LibraryTrack> links,
        Expression<Func<LibraryTrack, TResult>> projection,
        CancellationToken ct
    ) => links.Select(projection).ToListAsync(ct);

    private static IQueryable<LibraryTrack> PlayableLinks(MediaContext context, Ulid? library)
    {
        IQueryable<LibraryTrack> rows = context.LibraryTrack.AsNoTracking().Playable();
        if (library is { } only)
            rows = rows.Where(link => link.LibraryId == only);
        return rows;
    }

    public static IQueryable<LibraryTrack> ByIds(MediaContext context, Guid[] ids) =>
        PlayableLinks(context, library: null)
            .Where(link => ids.Contains(link.TrackId))
            .OrderBy(link => link.TrackId)
            .ThenBy(link => link.LibraryId);

    public static Task<List<TResult>> AlbumsAsync<TResult>(
        MediaContext context,
        Guid[] trackIds,
        Expression<Func<AlbumTrack, TResult>> projection,
        CancellationToken ct
    ) =>
        context
            .AlbumTrack.AsNoTracking()
            .Where(link => trackIds.Contains(link.TrackId))
            .Select(projection)
            .ToListAsync(ct);

    public static Task<List<TResult>> ArtistsAsync<TResult>(
        MediaContext context,
        Guid[] trackIds,
        Expression<Func<ArtistTrack, TResult>> projection,
        CancellationToken ct
    ) =>
        context
            .ArtistTrack.AsNoTracking()
            .Where(link => trackIds.Contains(link.TrackId))
            .Select(projection)
            .ToListAsync(ct);

    public static Task<List<TResult>> TrackGenresAsync<TResult>(
        MediaContext context,
        Guid[] trackIds,
        Expression<Func<MusicGenreTrack, TResult>> projection,
        CancellationToken ct
    ) =>
        context
            .MusicGenreTrack.AsNoTracking()
            .Where(link => trackIds.Contains(link.TrackId))
            .Select(projection)
            .ToListAsync(ct);

    public static Task<List<TResult>> AlbumGenresAsync<TResult>(
        MediaContext context,
        Guid[] albumIds,
        Expression<Func<AlbumMusicGenre, TResult>> projection,
        CancellationToken ct
    ) =>
        context
            .AlbumMusicGenre.AsNoTracking()
            .Where(link => albumIds.Contains(link.AlbumId))
            .Select(projection)
            .ToListAsync(ct);
}
