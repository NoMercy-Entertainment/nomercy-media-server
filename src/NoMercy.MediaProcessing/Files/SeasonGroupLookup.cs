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

using System.Globalization;
using System.Text.RegularExpressions;
using NoMercy.NmSystem.SystemCalls;
using NoMercy.Providers.TMDB.Client;
using NoMercy.Providers.TMDB.Models.Episode;
using NoMercy.Providers.TMDB.Models.TV;

namespace NoMercy.MediaProcessing.Files;

/// <summary>Finds the TMDB episode behind a release's season and episode number when TMDB
/// itself divides the show differently, through the orderings TMDB users keep.</summary>
public static partial class SeasonGroupLookup
{
    private const int StoryArcType = 5;

    /// <summary>The episode as TMDB numbers it, straight or through an ordering.</summary>
    public static async Task<TmdbEpisodeDetails?> DetailsAsync(int showId, int season, int episode)
    {
        TmdbEpisodeDetails? direct = await new TmdbEpisodeClient(showId, season, episode).Details(
            true
        );
        if (direct is not null)
            return direct;

        await foreach (TmdbEpisodeGroupEpisode place in PlacesAsync(showId, season, episode))
        {
            TmdbEpisodeDetails? found = await new TmdbEpisodeClient(
                showId,
                place.SeasonNumber,
                place.EpisodeNumber
            ).Details(true);
            if (found is not null)
                return found;
        }

        return null;
    }

    /// <summary>The answer of each ordering that has one, the ordering with the fewest parts first.</summary>
    public static async IAsyncEnumerable<TmdbEpisodeGroupEpisode> PlacesAsync(
        int showId,
        int season,
        int episode
    )
    {
        // Every part of an ordering can carry specials, so season 0 has no part of its own.
        if (season < 1)
            yield break;

        TmdbTvEpisodeGroups? orderings = await new TmdbTvClient(showId).EpisodeGroups(true);
        foreach (
            TmdbEpisodeGroupsResult ordering in (orderings?.Results ?? [])
                .Where(ordering => ordering.GroupCount >= season)
                .OrderBy(ordering => ordering.GroupCount)
        )
        {
            TmdbEpisodeGroupDetails? details = await new TmdbEpisodeGroupClient(
                ordering.Id
            ).Details(true);
            if (details is null)
                continue;

            TmdbEpisodeGroupEpisode? place = InSeasonOfTheSameNumber(
                details.Groups,
                season,
                episode
            );
            if (place is null && ordering.Type != StoryArcType)
                place = InPartOfOneLongSeason(details.Groups, season, episode);
            if (place is null)
                continue;

            Logger.App(
                $"S{season:D2}E{episode:D2} is TMDB S{place.SeasonNumber:D2}E{place.EpisodeNumber:D2} ({place.Name}), by the ordering '{ordering.Name}'"
            );
            yield return place;
        }
    }

    /// <summary>The part that holds most episodes of the asked season. A number past the season's
    /// own count continues into the extras behind it, never into a special in between.</summary>
    private static TmdbEpisodeGroupEpisode? InSeasonOfTheSameNumber(
        TmdbEpisodeGroup[] parts,
        int season,
        int episode
    )
    {
        TmdbEpisodeGroup? part = parts
            .Where(candidate => candidate.Episodes.Any(item => item.SeasonNumber == season))
            .MaxBy(candidate => candidate.Episodes.Count(item => item.SeasonNumber == season));
        if (part is null)
            return null;

        List<TmdbEpisodeGroupEpisode> ordered = [.. part.Episodes.OrderBy(item => item.Order)];
        List<TmdbEpisodeGroupEpisode> own = [.. ordered.Where(item => item.SeasonNumber == season)];
        int lastOwn = ordered.FindLastIndex(item => item.SeasonNumber == season);

        // An unreadable number is 0 or lower; ElementAtOrDefault answers null for it.
        return episode <= own.Count
            ? own.ElementAtOrDefault(episode - 1)
            : ordered.Skip(lastOwn + 1).ElementAtOrDefault(episode - own.Count - 1);
    }

    /// <summary>TMDB keeps the whole show in one season and the ordering cuts it into the
    /// released ones: "Season 3" there holds S01E48 to S01E59.</summary>
    private static TmdbEpisodeGroupEpisode? InPartOfOneLongSeason(
        TmdbEpisodeGroup[] parts,
        int season,
        int episode
    )
    {
        List<TmdbEpisodeGroup> seasons =
        [
            .. parts
                .Where(part => part.Episodes.Any(item => item.SeasonNumber > 0))
                .OrderBy(part => part.Order),
        ];
        int tmdbSeasons = seasons
            .SelectMany(part => part.Episodes)
            .Where(item => item.SeasonNumber > 0)
            .Select(item => item.SeasonNumber)
            .Distinct()
            .Count();
        if (tmdbSeasons != 1 || seasons.Count < 2)
            return null;

        // "Season 3: Part 1" and "Season 3: Part 2" are one season, so a number in
        // the name goes before the position.
        bool numbered = seasons.TrueForAll(part => NumberIn(part.Name) is not null);
        IEnumerable<TmdbEpisodeGroup> wanted = numbered
            ? seasons.Where(part => NumberIn(part.Name) == season)
            : seasons.Skip(season - 1).Take(1);

        return wanted
            .SelectMany(part => part.Episodes.OrderBy(item => item.Order))
            .Where(item => item.SeasonNumber > 0)
            .ElementAtOrDefault(episode - 1);
    }

    private static int? NumberIn(string name) =>
        FirstNumber().Match(name) is { Success: true } number
            ? int.Parse(number.Value, CultureInfo.InvariantCulture)
            : null;

    [GeneratedRegex(
        "(?<![0-9])[0-9]{1,3}(?![0-9])",
        RegexOptions.None,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex FirstNumber();
}
