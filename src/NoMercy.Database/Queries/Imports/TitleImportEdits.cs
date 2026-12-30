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
using NoMercy.Database.Models.Common;
using NoMercy.Database.Models.Movies;

namespace NoMercy.Database.Queries.Imports;

public static class TitleImportEdits
{
    public static Task StoreKeywords(MediaContext context, IEnumerable<Keyword> keywords)
    {
        return context
            .Keywords.UpsertRange(keywords)
            .On(v => new { v.Id })
            .WhenMatched((stored, incoming) => new() { Id = incoming.Id, Name = incoming.Name })
            .RunAsync();
    }

    public static Task StoreCompanies(MediaContext context, List<Company> companies)
    {
        return StoreByIdAsync(
            context.Companies,
            companies,
            company => new { company.Id },
            (stored, incoming) =>
                new()
                {
                    Id = incoming.Id,
                    Name = incoming.Name,
                    Description = incoming.Description,
                    Headquarters = incoming.Headquarters,
                    Homepage = incoming.Homepage,
                    Logo = incoming.Logo,
                    OriginCountry = incoming.OriginCountry,
                    ParentCompany = incoming.ParentCompany,
                }
        );
    }

    public static Task StoreWatchProviders(MediaContext context, List<WatchProvider> watchProviders)
    {
        return StoreByIdAsync(
            context.WatchProviders,
            watchProviders,
            provider => new { provider.Id },
            (stored, incoming) =>
                new()
                {
                    Id = incoming.Id,
                    Name = incoming.Name,
                    Logo = incoming.Logo,
                    DisplayPriority = incoming.DisplayPriority,
                }
        );
    }

    private static Task StoreByIdAsync<TEntity>(
        DbSet<TEntity> table,
        List<TEntity> rows,
        Expression<Func<TEntity, object>> key,
        Expression<Func<TEntity, TEntity, TEntity>> update
    )
        where TEntity : class => table.UpsertRange(rows).On(key).WhenMatched(update).RunAsync();

    public static IEnumerable<Certification> Certifications(MediaContext context) =>
        context.Certifications.AsEnumerable();
}
