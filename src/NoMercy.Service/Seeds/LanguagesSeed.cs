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
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Queries.Seeds;
using NoMercy.NmSystem.SystemCalls;
using NoMercy.Providers.TMDB.Client;
using Serilog.Events;

namespace NoMercy.Service.Seeds;

public static class LanguagesSeed
{
    public static async Task Init(this MediaContext dbContext)
    {
        bool hasLanguages = await CatalogSeedQueries.HasLanguageRowsAsync(dbContext);
        if (hasLanguages)
            return;

        Logger.Setup("Adding Languages", LogEventLevel.Verbose);

        TmdbConfigClient configClient = new();

        Language[] languages = (await configClient.Languages())
            ?.ToList()
            .ConvertAll<Language>(language =>
                new()
                {
                    Iso6391 = language.Iso6391,
                    EnglishName = language.EnglishName,
                    Name = language.Name,
                }
            )
            .ToArray()
            ?? [];

        try
        {
            await CatalogSeedQueries.StoreLanguageRowsAsync(dbContext, languages);
        }
        catch (Exception e)
        {
            Logger.Setup($"Languages seed failed: {e.Message}", LogEventLevel.Warning);
        }
    }
}
