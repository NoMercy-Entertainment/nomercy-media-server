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
using NoMercy.Database.Models.Common;

namespace NoMercy.Database.Queries.Anime;

public static class ImportAnimeEdits
{
    public static async Task<int> ResolveAnimeThemeIdAsync(MediaContext context, string name)
    {
        string trimmed = name.Trim();
        string folded = trimmed.ToLower();
        AnimeTheme? existing = await context
            .AnimeThemes.AsNoTracking()
            .OrderBy(t => t.Id)
            .FirstOrDefaultAsync(t => t.Name.Trim().ToLower() == folded);
        if (existing is not null)
            return existing.Id;

        AnimeTheme created = new() { Name = trimmed };
        context.AnimeThemes.Add(created);
        await context.SaveChangesAsync();

        return created.Id;
    }

    public static Task FillAnimeThemeDescriptionAsync(
        MediaContext context,
        int animeThemeId,
        string description
    )
    {
        return context
            .AnimeThemes.Where(t =>
                t.Id == animeThemeId && (t.Description == null || t.Description == "")
            )
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.Description, description));
    }

    public static async Task<int> ResolveAnimeDemographicIdAsync(MediaContext context, string name)
    {
        string trimmed = name.Trim();
        string folded = trimmed.ToLower();
        AnimeDemographic? existing = await context
            .AnimeDemographics.AsNoTracking()
            .OrderBy(d => d.Id)
            .FirstOrDefaultAsync(d => d.Name.Trim().ToLower() == folded);
        if (existing is not null)
            return existing.Id;

        AnimeDemographic created = new() { Name = trimmed };
        context.AnimeDemographics.Add(created);
        await context.SaveChangesAsync();

        return created.Id;
    }

    public static async Task<int> ResolveAnimeSeasonIdAsync(
        MediaContext context,
        int year,
        string quarter
    )
    {
        AnimeSeason? existing = await context
            .AnimeSeasons.AsNoTracking()
            .FirstOrDefaultAsync(s => s.Year == year && s.Quarter == quarter);
        if (existing is not null)
            return existing.Id;

        AnimeSeason created = new() { Year = year, Quarter = quarter };
        context.AnimeSeasons.Add(created);
        await context.SaveChangesAsync();

        return created.Id;
    }
}
