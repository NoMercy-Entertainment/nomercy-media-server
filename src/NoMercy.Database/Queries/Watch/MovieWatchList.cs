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
using NoMercy.Database.Queries.Libraries;
using NoMercy.Database.Queries.Progress;
using NoMercy.Database.Viewers;
using NoMercy.NmSystem.Domain;

namespace NoMercy.Database.Queries.Watch;

/// <summary>A movie plays as a playlist of one.</summary>
internal sealed class MovieWatchList(
    IDbContextFactory<MediaContext> contextFactory,
    int movieId,
    Viewer viewer
) : PlacedWatchList(contextFactory)
{
    protected override IQueryable<PlacedFile> Files(MediaContext context) =>
        context.VideoFiles.OfMovie(movieId);

    protected override Task<bool> Shows(MediaContext context, CancellationToken ct) =>
        context.Movies.Where(movie => movie.Id == movieId).ForUser(viewer.UserId).AnyAsync(ct);

    // The old call does not find a movie without a file.
    protected override int? Answer(int items) =>
        items switch
        {
            0 => null,
            _ => items,
        };

    protected override async Task<List<WatchEntry>> Read(
        MediaContext context,
        List<PlacedItem> page,
        int offset,
        List<Ulid> fileIds,
        CancellationToken ct
    )
    {
        PlayerData data = new(viewer, fileIds, MediaTypes.MovieMediaType, ListArt: false);
        Dictionary<int, Movie> movies = await data.Movies(
            context,
            [.. page.Select(item => item.ItemId)],
            ct
        );

        return [.. page.Select(item => new WatchEntry(null, movies[item.ItemId], null))];
    }
}
