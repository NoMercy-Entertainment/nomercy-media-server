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

/// <summary>A collection's movies by release date, numbered from 1.</summary>
internal sealed class CollectionWatchList(
    IDbContextFactory<MediaContext> contextFactory,
    int collectionId,
    Viewer viewer
) : PlacedWatchList(contextFactory)
{
    protected override IQueryable<PlacedFile> Files(MediaContext context) =>
        context.VideoFiles.OfCollection(context.CollectionMovie, collectionId);

    protected override Task<bool> Shows(MediaContext context, CancellationToken ct) =>
        context
            .Collections.Where(collection => collection.Id == collectionId)
            .ForUser(viewer.UserId)
            .AnyAsync(ct);

    protected override Task<int?> NamedId(
        MediaContext context,
        int season,
        int episode,
        CancellationToken ct
    )
    {
        if (season != 0 || episode < 1)
            return Task.FromResult<int?>(null);

        return Files(context)
            .Items()
            .InPlayOrder()
            .Skip(episode - 1)
            .Select(item => (int?)item.ItemId)
            .FirstOrDefaultAsync(ct);
    }

    protected override async Task<List<WatchEntry>> Read(
        MediaContext context,
        List<PlacedItem> page,
        int offset,
        List<Ulid> fileIds,
        CancellationToken ct
    )
    {
        PlayerData data = new(viewer, fileIds, MediaTypes.CollectionMediaType, ListArt: true);
        Dictionary<int, Movie> movies = await data.Movies(
            context,
            [.. page.Select(item => item.ItemId)],
            ct
        );

        return
        [
            .. page.Select(
                (item, at) => new WatchEntry(null, movies[item.ItemId], offset + at + 1)
            ),
        ];
    }
}
