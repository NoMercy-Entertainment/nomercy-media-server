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
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Queries.Libraries;
using NoMercy.Database.Queries.Progress;
using NoMercy.Database.Viewers;
using NoMercy.NmSystem.Domain;

namespace NoMercy.Database.Queries.Watch;

/// <summary>A show's episodes: season order, then the extras (season 0).</summary>
internal sealed class TvWatchList(
    IDbContextFactory<MediaContext> contextFactory,
    int tvId,
    Viewer viewer
) : PlacedWatchList(contextFactory)
{
    protected override IQueryable<PlacedFile> Files(MediaContext context) =>
        context.VideoFiles.FromSeasonZero().OfShow(tvId);

    protected override Task<bool> Shows(MediaContext context, CancellationToken ct) =>
        context.Tvs.Where(tv => tv.Id == tvId).ForUser(viewer.UserId).AnyAsync(ct);

    protected override Task<int?> NamedId(
        MediaContext context,
        int season,
        int episode,
        CancellationToken ct
    ) =>
        Files(context)
            .Items()
            .AtPlace(PlaylistBricks.EpisodePlace(season, episode))
            .InPlayOrder()
            .Select(item => (int?)item.ItemId)
            .FirstOrDefaultAsync(ct);

    protected override async Task<List<WatchEntry>> Read(
        MediaContext context,
        List<PlacedItem> page,
        int offset,
        List<Ulid> fileIds,
        CancellationToken ct
    )
    {
        PlayerData data = new(viewer, fileIds, MediaTypes.TvMediaType, ListArt: false);
        Dictionary<int, Episode> episodes = await data.Episodes(
            context,
            [.. page.Select(item => item.ItemId)],
            ct
        );

        return [.. page.Select(item => new WatchEntry(episodes[item.ItemId], null, null))];
    }
}
