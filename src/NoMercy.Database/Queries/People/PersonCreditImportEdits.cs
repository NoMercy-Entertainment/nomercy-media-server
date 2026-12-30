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
using NoMercy.Database.Models.People;
using NoMercy.Database.Queries.Imports;

namespace NoMercy.Database.Queries.People;

public static class PersonCreditImportEdits
{
    private static readonly Expression<Func<Cast, Cast, Cast>> CopyCast =
        ImportRowUpserts.Copy<Cast>(
            nameof(Cast.CreditId),
            nameof(Cast.MovieId),
            nameof(Cast.TvId),
            nameof(Cast.SeasonId),
            nameof(Cast.EpisodeId),
            nameof(Cast.PersonId),
            nameof(Cast.RoleId)
        );

    private static readonly Expression<Func<Crew, Crew, Crew>> CopyCrew =
        ImportRowUpserts.Copy<Crew>(
            nameof(Crew.CreditId),
            nameof(Crew.MovieId),
            nameof(Crew.TvId),
            nameof(Crew.SeasonId),
            nameof(Crew.EpisodeId),
            nameof(Crew.PersonId),
            nameof(Crew.JobId)
        );

    public static Role[] FindRoles(MediaContext context, Cast[] rows) =>
        context
            .Roles.Where(role => rows.Select(row => row.CreditId).Contains(role.CreditId))
            .ToArray();

    public static Job[] FindJobs(MediaContext context, Crew[] rows) =>
        context
            .Jobs.Where(job => rows.Select(row => row.CreditId).Contains(job.CreditId))
            .ToArray();

    public static Task StoreCastAsync(MediaContext context, Cast[] rows, CreditOwner owner)
    {
        Expression<Func<Cast, object>> key = owner switch
        {
            CreditOwner.Movie => cast => new
            {
                cast.CreditId,
                cast.MovieId,
                cast.RoleId,
            },
            CreditOwner.Show => cast => new
            {
                cast.CreditId,
                cast.TvId,
                cast.RoleId,
            },
            CreditOwner.Season => cast => new
            {
                cast.CreditId,
                cast.SeasonId,
                cast.RoleId,
            },
            CreditOwner.Episode => cast => new
            {
                cast.CreditId,
                cast.EpisodeId,
                cast.RoleId,
            },
            _ => throw new ArgumentOutOfRangeException(),
        };
        return ImportRowUpserts.StoreAsync(context.Casts, rows, key, CopyCast);
    }

    public static Task StoreCrewAsync(MediaContext context, Crew[] rows, CreditOwner owner)
    {
        Expression<Func<Crew, object>> key = owner switch
        {
            CreditOwner.Movie => crew => new
            {
                crew.CreditId,
                crew.MovieId,
                crew.JobId,
            },
            CreditOwner.Show => crew => new
            {
                crew.CreditId,
                crew.TvId,
                crew.JobId,
            },
            CreditOwner.Season => crew => new
            {
                crew.CreditId,
                crew.SeasonId,
                crew.JobId,
            },
            CreditOwner.Episode => crew => new
            {
                crew.CreditId,
                crew.EpisodeId,
                crew.JobId,
            },
            _ => throw new ArgumentOutOfRangeException(),
        };
        return ImportRowUpserts.StoreAsync(context.Crews, rows, key, CopyCrew);
    }

    public static async Task RemoveShowCreditsAsync(MediaContext context, int tvId)
    {
        await context.Casts.Where(cast => cast.TvId == tvId).ExecuteDeleteAsync();
        await context.Crews.Where(crew => crew.TvId == tvId).ExecuteDeleteAsync();
    }
}
