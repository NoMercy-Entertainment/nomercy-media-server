// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using Microsoft.EntityFrameworkCore;
using NoMercy.Database.Models.TvShows;

namespace NoMercy.Database.Queries.TvShows;

public static class EpisodeImportEdits
{
    public static async Task SaveAddedEpisodeAsync(MediaContext context, Episode episode)
    {
        context.Episodes.Add(episode);
        await context.SaveChangesAsync();
    }

    public static Task StoreEpisodes(MediaContext context, IEnumerable<Episode> episodes)
    {
        return context
            .Episodes.UpsertRange([.. episodes])
            .On(e => new { e.Id })
            .WhenMatched(
                (stored, incoming) =>
                    new()
                    {
                        Id = incoming.Id,
                        Title = incoming.Title,
                        AirDate = incoming.AirDate,
                        EpisodeNumber = incoming.EpisodeNumber,
                        Overview = incoming.Overview,
                        ProductionCode = incoming.ProductionCode,
                        SeasonNumber = incoming.SeasonNumber,
                        Still = incoming.Still,
                        TvId = incoming.TvId,
                        SeasonId = incoming.SeasonId,
                    }
            )
            .RunAsync();
    }
}
