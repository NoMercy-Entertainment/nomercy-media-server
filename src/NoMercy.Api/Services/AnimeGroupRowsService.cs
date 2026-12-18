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

using NoMercy.Api.DTOs.Media.Components;
using NoMercy.Data.Repositories;
using NoMercy.Database.Queries.Anime;
using NoMercy.Database.Queries.Settings;

namespace NoMercy.Api.Services;

/// <summary>One row of group cards on the library overview: its id, its title, where "see all" goes.</summary>
public sealed record AnimeGroupRow(string Id, string Title, string Link, List<GroupCardData> Cards);

/// <summary>
/// The anime themes, demographics and seasons as rows of group cards. Today's /libraries
/// routes and the Rune page both read them here, so the two cannot drift apart.
/// </summary>
public class AnimeGroupRowsService(
    IAnimeThemeRepository animeThemeRepository,
    IAnimeDemographicRepository animeDemographicRepository,
    IAnimeSeasonRepository animeSeasonRepository,
    ServerConfigurationQueries serverConfigurationRepository,
    TimeProvider timeProvider
)
{
    /// <summary>
    /// None when no video library holds a themed title; a group with no title to play and a
    /// row with no group are left out. The order of each row is a server setting.
    /// </summary>
    public async Task<List<AnimeGroupRow>> LoadAsync(
        Guid userId,
        string language,
        LibraryOverview overview,
        int take,
        CancellationToken ct
    )
    {
        if (
            !LibraryNavigation.HasVideo(overview.Libraries.Select(entry => entry.Library))
            || !await animeThemeRepository.AnyThemedTitlesAsync(ct)
        )
            return [];

        DateOnly today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);

        // The anime repositories share one scoped context, so the rows load one after another.
        List<int> themeIds = await animeThemeRepository.GetTopThemeIdsAsync(
            userId,
            await OrderAsync(
                ServerConfigurationKeys.AnimeCarouselOrderThemes,
                AnimeGroupKind.Theme,
                ct
            ),
            today,
            take,
            ct
        );
        List<GroupCardData> themes =
        [
            .. (
                await animeThemeRepository.GetThemesWithCountsByIdsAsync(
                    userId,
                    language,
                    themeIds,
                    ct
                )
            )
                .Where(theme => theme.TvShowsWithVideo > 0 || theme.MoviesWithVideo > 0)
                .Select(theme => new GroupCardData(theme)),
        ];

        List<int> demographicIds = await animeDemographicRepository.GetTopDemographicIdsAsync(
            userId,
            await OrderAsync(
                ServerConfigurationKeys.AnimeCarouselOrderDemographics,
                AnimeGroupKind.Demographic,
                ct
            ),
            today,
            take,
            ct
        );
        List<GroupCardData> demographics =
        [
            .. (
                await animeDemographicRepository.GetDemographicsWithCountsByIdsAsync(
                    userId,
                    language,
                    demographicIds,
                    ct
                )
            )
                .Where(demographic =>
                    demographic.TvShowsWithVideo > 0 || demographic.MoviesWithVideo > 0
                )
                .Select(demographic => new GroupCardData(demographic)),
        ];

        List<int> seasonIds = await animeSeasonRepository.GetTopSeasonIdsAsync(
            userId,
            await OrderAsync(
                ServerConfigurationKeys.AnimeCarouselOrderSeasons,
                AnimeGroupKind.Season,
                ct
            ),
            today,
            take,
            ct
        );
        List<GroupCardData> seasons =
        [
            .. (await animeSeasonRepository.GetSeasonsWithCountsByIdsAsync(userId, seasonIds, ct))
                .Where(season => season.TvShowsWithVideo > 0 || season.MoviesWithVideo > 0)
                .Select(season => new GroupCardData(season)),
        ];

        return
        [
            .. new AnimeGroupRow[]
            {
                new("anime_themes", "Anime Themes", "/anime/themes", themes),
                new(
                    "anime_demographics",
                    "Anime Demographics",
                    "/anime/demographics",
                    demographics
                ),
                new("anime_seasons", "Anime Seasons", "/anime/seasons", seasons),
            }.Where(row => row.Cards.Count > 0),
        ];
    }

    private async Task<AnimeCarouselOrder> OrderAsync(
        string key,
        AnimeGroupKind kind,
        CancellationToken ct
    ) =>
        AnimeCarouselOrderParser.Parse(
            await serverConfigurationRepository.GetValueAsync(key, ct),
            kind
        );
}
