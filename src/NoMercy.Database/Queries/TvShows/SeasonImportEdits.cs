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

public static class SeasonImportEdits
{
    public static Task StoreAsync(MediaContext context, IEnumerable<Season> seasons)
    {
        return context
            .Seasons.UpsertRange([.. seasons])
            .On(s => new { s.Id })
            .WhenMatched(
                (stored, incoming) =>
                    new()
                    {
                        Id = incoming.Id,
                        Title = incoming.Title,
                        AirDate = incoming.AirDate,
                        EpisodeCount = incoming.EpisodeCount,
                        Overview = incoming.Overview,
                        Poster = incoming.Poster,
                        SeasonNumber = incoming.SeasonNumber,
                        TvId = incoming.TvId,
                    }
            )
            .RunAsync();
    }

    public static Task UpdateAsync(MediaContext context, Season season)
    {
        // Refresh an existing season's metadata in place. TvId is intentionally
        // excluded so the foreign-key link to its show is never altered.
        return context
            .Seasons.Where(s => s.Id == season.Id)
            .ExecuteUpdateAsync(setters =>
                setters
                    .SetProperty(s => s.Title, season.Title)
                    .SetProperty(s => s.AirDate, season.AirDate)
                    .SetProperty(s => s.EpisodeCount, season.EpisodeCount)
                    .SetProperty(s => s.Overview, season.Overview)
                    .SetProperty(s => s.Poster, season.Poster)
                    .SetProperty(s => s.SeasonNumber, season.SeasonNumber)
            );
    }

    public static async Task<bool> RemoveSeasonAsync(MediaContext context, int seasonId)
    {
        Season? season = await context.Seasons.FirstOrDefaultAsync(s => s.Id == seasonId);

        if (season is null)
            return false;

        context.Seasons.Remove(season);
        await context.SaveChangesAsync();

        return true;
    }
}
