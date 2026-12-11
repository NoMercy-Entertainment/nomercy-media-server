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

using NoMercy.Database.Queries.Anime;
using NoMercy.NmSystem.Extensions;

namespace NoMercy.Pages.Media.Cards;

/// <summary>One group as a group card draws it: an anime theme, demographic or season.</summary>
public sealed record PageGroup
{
    public const string PosterShape = "poster";

    public required string Kind { get; init; }
    public required string Title { get; init; }
    public required string Link { get; init; }

    /// <summary>The season name (winter, spring, summer, fall) of a season group, with its <see cref="Year"/>.</summary>
    public string? Season { get; init; }
    public int? Year { get; init; }
    public string? Overview { get; init; }
    public required string Icon { get; init; }
    public required string AccentColor { get; init; }
    public string ItemShape { get; init; } = PosterShape;
    public required object ItemPosters { get; init; }
    public required int HaveItems { get; init; }
    public required int NumberOfItems { get; init; }

    /// <summary>The accent of a group whose front posters carry no color.</summary>
    public const string NeutralAccentColor = "#64748b";

    /// <summary>An anime theme, demographic or season, with the values today's group card sends.</summary>
    public static PageGroup Of(AnimeGroupRow row)
    {
        PagePoster[] posters = [.. row.Posters.Select(PagePoster.Of)];
        bool isSeason = row.Kind == AnimeGroupKind.Season;
        // A season has no name: its title is a sort key, and the card reads the season and the year.
        string title = isSeason switch
        {
            true => $"{row.Year:D4}-{row.Quarter}",
            false => row.Name.ToTitleCase(),
        };

        return new()
        {
            Kind = row.Kind switch
            {
                AnimeGroupKind.Theme => "anime-theme",
                AnimeGroupKind.Demographic => "anime-demographic",
                _ => "anime-season",
            },
            Title = title,
            Link = $"/anime/{PathOf(row.Kind)}/{row.Id}",
            Season = isSeason switch
            {
                true => row.Quarter.ToLowerInvariant(),
                false => null,
            },
            Year = isSeason switch
            {
                true => row.Year,
                false => null,
            },
            Overview = row.Kind switch
            {
                AnimeGroupKind.Theme => row.Description,
                _ => null,
            },
            Icon = GroupCardIcons.For(title),
            AccentColor =
                posters
                    .Take(GroupItemPosters.FrontPosters)
                    .Select(poster => poster.Color)
                    .FirstOrDefault(color => !string.IsNullOrEmpty(color)) ?? NeutralAccentColor,
            ItemPosters = posters,
            HaveItems = row.MoviesWithVideo + row.TvShowsWithVideo,
            NumberOfItems = row.TotalMovies + row.TotalTvShows,
        };
    }

    /// <summary>The path part of the page that lists every group of <paramref name="kind"/>.</summary>
    public static string PathOf(AnimeGroupKind kind) =>
        kind switch
        {
            AnimeGroupKind.Theme => "themes",
            AnimeGroupKind.Demographic => "demographics",
            _ => "seasons",
        };
}
