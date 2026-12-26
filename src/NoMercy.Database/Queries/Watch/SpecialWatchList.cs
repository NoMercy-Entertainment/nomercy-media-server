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
using NoMercy.Database.Queries.Progress;
using NoMercy.Database.Viewers;
using NoMercy.NmSystem.Domain;

namespace NoMercy.Database.Queries.Watch;

/// <summary>A special's items in its own order, numbered from 0 over every item, playable or not.</summary>
internal sealed class SpecialWatchList(
    IDbContextFactory<MediaContext> contextFactory,
    Ulid specialId,
    Viewer viewer
) : PlacedWatchList(contextFactory)
{
    protected override IQueryable<PlacedFile> Files(MediaContext context) =>
        context.SpecialFiles(specialId);

    // The old call does not find a special with nothing to play.
    protected override int? Answer(int items) =>
        items switch
        {
            0 => null,
            _ => items,
        };

    protected override Task<int?> NamedId(
        MediaContext context,
        int season,
        int episode,
        CancellationToken ct
    )
    {
        if (season != 0)
            return Task.FromResult<int?>(null);

        return context
            .SpecialItems.InSpecialOrder(specialId)
            .Skip(episode)
            .Select(item => item.EpisodeId ?? item.MovieId)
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
        List<SpecialSlot> slots = await context
            .SpecialItems.SlotsAt(specialId, [.. page.Select(item => (int)item.Place)])
            .ToListAsync(ct);
        List<SpecialSlot> asked = [.. page.Select(item => SlotOf(slots, item))];

        // A slot with an episode plays the episode, so its movie is not read.
        PlayerData episodeData = new(viewer, fileIds, PlaylistType: null, ListArt: true);
        Dictionary<int, Episode> episodes = await episodeData.Episodes(
            context,
            [.. asked.Select(slot => slot.EpisodeId).OfType<int>()],
            ct
        );
        PlayerData movieData = episodeData with { PlaylistType = MediaTypes.SpecialMediaType };
        Dictionary<int, Movie> movies = await movieData.Movies(
            context,
            [.. asked.Where(slot => slot.EpisodeId is null).Select(slot => slot.MovieId!.Value)],
            ct
        );

        return [.. asked.Select(slot => Entry(slot, episodes, movies))];
    }

    private static SpecialSlot SlotOf(List<SpecialSlot> slots, PlacedItem item) =>
        slots.First(slot =>
            slot.Order == item.Place && (slot.EpisodeId ?? slot.MovieId) == item.ItemId
        );

    private static WatchEntry Entry(
        SpecialSlot slot,
        Dictionary<int, Episode> episodes,
        Dictionary<int, Movie> movies
    )
    {
        if (slot.EpisodeId is { } episodeId)
            return new(episodes[episodeId], null, slot.Index);

        return new(null, movies[slot.MovieId!.Value], slot.Index);
    }
}
