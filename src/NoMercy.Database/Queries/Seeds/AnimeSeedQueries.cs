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

namespace NoMercy.Database.Queries.Seeds;

public static class AnimeSeedQueries
{
    public static Task<List<AnimeTheme>> ThemesAsync(MediaContext context) =>
        context.AnimeThemes.OrderBy(theme => theme.Id).ToListAsync();

    public static void AddTheme(MediaContext context, string name, string? description) =>
        context.AnimeThemes.Add(new() { Name = name, Description = description });

    public static Task<List<string>> DemographicsAsync(MediaContext context) =>
        context.AnimeDemographics.Select(row => row.Name).ToListAsync();

    public static void AddDemographic(MediaContext context, string name) =>
        context.AnimeDemographics.Add(new() { Name = name });
}
