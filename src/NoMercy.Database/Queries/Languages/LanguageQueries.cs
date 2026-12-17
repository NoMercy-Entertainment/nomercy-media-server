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
using NoMercy.Database.Models.Common;
using NoMercy.Database.Models.Libraries;

namespace NoMercy.Database.Queries.Languages;

/// <summary>The languages and countries the server knows, and the libraries' language rows.</summary>
public sealed class LanguageQueries(IDbContextFactory<MediaContext> contextFactory)
{
    public async Task<List<Language>> GetLanguagesAsync()
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();

        return await context.Languages.AsNoTracking().ToListAsync();
    }

    public async Task<List<Country>> GetCountriesAsync(CancellationToken ct = default)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context.Countries.AsNoTracking().ToListAsync(ct);
    }

    public async Task<List<LanguageLibrary>> GetLanguagesAsync(string[] list)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();

        return await context
            .LanguageLibrary.Where(language => list.Contains(language.Language.Iso6391))
            .ToListAsync();
    }
}
