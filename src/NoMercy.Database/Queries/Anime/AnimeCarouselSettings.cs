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

namespace NoMercy.Database.Queries.Anime;

/// <summary>The server setting that orders each anime carousel on the library overview.</summary>
public sealed class AnimeCarouselSettings(IDbContextFactory<AppDbContext> contextFactory)
{
    // Values: random_daily, newest, most_titles or most_watched. Unset uses the default of each kind.
    public const string ThemesKey = "anime_carousel_order_themes";
    public const string DemographicsKey = "anime_carousel_order_demographics";
    public const string SeasonsKey = "anime_carousel_order_seasons";

    public static string KeyOf(AnimeGroupKind kind) =>
        kind switch
        {
            AnimeGroupKind.Theme => ThemesKey,
            AnimeGroupKind.Demographic => DemographicsKey,
            AnimeGroupKind.Season => SeasonsKey,
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
        };

    /// <summary>The order the server owner chose for <paramref name="kind"/>, or the default of that kind.</summary>
    public async Task<AnimeCarouselOrder> Order(AnimeGroupKind kind, CancellationToken ct)
    {
        await using AppDbContext context = await contextFactory.CreateDbContextAsync(ct);

        string key = KeyOf(kind);
        string? value = await context
            .Configuration.AsNoTracking()
            .Where(row => row.Key == key)
            .Select(row => row.Value)
            .FirstOrDefaultAsync(ct);

        return AnimeCarouselOrderParser.Parse(value, kind);
    }
}
