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
using NoMercy.Database.Models.TvShows;

namespace NoMercy.Database.Queries.TvShows;

public static class TvImportEdits
{
    public static async Task AddAsync(MediaContext context, Tv tv, bool folderDateIsReal)
    {
        await context
            .Tvs.Upsert(tv)
            .On(show => new { show.Id })
            .WhenMatched(UpdateStoredShow)
            .RunAsync();

        // Without a real folder date, the database owns CreatedAt.
        if (folderDateIsReal)
            await context
                .Tvs.Where(show => show.Id == tv.Id)
                .ExecuteUpdateAsync(set =>
                    set.SetProperty(show => show.CreatedAt, show => tv.CreatedAt)
                );

        await context.SaveChangesAsync();
        await LinkExistingRelatedTitlesAsync(context, tv.Id);
    }

    private static async Task LinkExistingRelatedTitlesAsync(MediaContext context, int id)
    {
        await context
            .Recommendations.Where(row => row.MediaId == id && row.TvToId == null)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.TvToId, id));
        await context
            .Similar.Where(row => row.MediaId == id && row.TvToId == null)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.TvToId, id));
    }

    private static readonly Expression<Func<Tv, Tv, Tv>> UpdateStoredShow = (stored, incoming) =>
        new()
        {
            Id = incoming.Id,
            Backdrop = incoming.Backdrop,
            Duration = incoming.Duration,
            FirstAirDate = incoming.FirstAirDate,
            Homepage = incoming.Homepage,
            ImdbId = incoming.ImdbId,
            InProduction = incoming.InProduction,
            LastEpisodeToAir = incoming.LastEpisodeToAir,
            NextEpisodeToAir = incoming.NextEpisodeToAir,
            NumberOfEpisodes = incoming.NumberOfEpisodes,
            NumberOfSeasons = incoming.NumberOfSeasons,
            OriginCountry = incoming.OriginCountry,
            OriginalLanguage = incoming.OriginalLanguage,
            Overview = incoming.Overview,
            Popularity = incoming.Popularity,
            Poster = incoming.Poster,
            SpokenLanguages = incoming.SpokenLanguages,
            Status = incoming.Status,
            Tagline = incoming.Tagline,
            Title = incoming.Title,
            TitleSort = incoming.TitleSort,
            Trailer = incoming.Trailer,
            TvdbId = incoming.TvdbId,
            Type = incoming.Type,
            VoteAverage = incoming.VoteAverage,
            VoteCount = incoming.VoteCount,
            Folder = incoming.Folder,
            LibraryId = incoming.LibraryId,
            MediaType = incoming.MediaType,
        };
}
