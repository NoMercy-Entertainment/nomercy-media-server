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

/// <summary>The name part of one group. A season has no name: it is read by year and quarter.</summary>
internal sealed record GroupHeadRow(
    int Id,
    string Name,
    string? TranslatedName,
    string? Description,
    int Year,
    string Quarter
)
{
    // The ranking sorts themes and demographics by their own name, seasons by "year quarter".
    public GroupHead ForRanking(AnimeGroupKind kind) =>
        kind switch
        {
            AnimeGroupKind.Season => new(Id, $"{Year} {Quarter}", Year, Quarter),
            _ => new(Id, Name, Year, Quarter),
        };
}

/// <summary>The groups of one kind that hold a title the user sees, with the name in the user's language.</summary>
internal static class AnimeGroupHeads
{
    public static IQueryable<GroupHeadRow> HeadsOf(
        this MediaContext context,
        AnimeGroupKind kind,
        Guid userId,
        string language
    )
    {
        IQueryable<int> seen = context.GroupsSeenBy(kind, userId);

        return kind switch
        {
            AnimeGroupKind.Theme => Themes(context, seen, language),
            AnimeGroupKind.Demographic => Demographics(context, seen, language),
            AnimeGroupKind.Season => Seasons(context, seen),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
        };
    }

    private static IQueryable<GroupHeadRow> Themes(
        MediaContext context,
        IQueryable<int> seen,
        string language
    ) =>
        context
            .AnimeThemes.AsNoTracking()
            .Where(theme => seen.Contains(theme.Id))
            .Select(theme => new GroupHeadRow(
                theme.Id,
                theme.Name,
                theme
                    .Translations.Where(text => text.Iso6391 == language)
                    .Select(text => text.Name)
                    .FirstOrDefault(),
                theme.Description,
                0,
                string.Empty
            ));

    private static IQueryable<GroupHeadRow> Demographics(
        MediaContext context,
        IQueryable<int> seen,
        string language
    ) =>
        context
            .AnimeDemographics.AsNoTracking()
            .Where(demographic => seen.Contains(demographic.Id))
            .Select(demographic => new GroupHeadRow(
                demographic.Id,
                demographic.Name,
                demographic
                    .Translations.Where(text => text.Iso6391 == language)
                    .Select(text => text.Name)
                    .FirstOrDefault(),
                null,
                0,
                string.Empty
            ));

    private static IQueryable<GroupHeadRow> Seasons(MediaContext context, IQueryable<int> seen) =>
        context
            .AnimeSeasons.AsNoTracking()
            .Where(season => seen.Contains(season.Id))
            .Select(season => new GroupHeadRow(
                season.Id,
                string.Empty,
                null,
                null,
                season.Year,
                season.Quarter
            ));
}
