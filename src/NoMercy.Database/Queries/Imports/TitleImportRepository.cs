// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using NoMercy.Database.Models.Common;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Queries.Anime;

namespace NoMercy.Database.Queries.Imports;

public abstract class TitleImportRepository(MediaContext context)
{
    protected MediaContext Context { get; } = context;

    public Task<int> ResolveAnimeThemeIdAsync(string name) =>
        ImportAnimeEdits.ResolveAnimeThemeIdAsync(Context, name);

    public Task FillAnimeThemeDescriptionAsync(int animeThemeId, string description) =>
        ImportAnimeEdits.FillAnimeThemeDescriptionAsync(Context, animeThemeId, description);

    public Task<int> ResolveAnimeDemographicIdAsync(string name) =>
        ImportAnimeEdits.ResolveAnimeDemographicIdAsync(Context, name);

    public Task StoreCompanies(List<Company> companies) =>
        TitleImportEdits.StoreCompanies(Context, companies);

    public Task StoreWatchProviders(List<WatchProvider> watchProviders) =>
        TitleImportEdits.StoreWatchProviders(Context, watchProviders);
}
