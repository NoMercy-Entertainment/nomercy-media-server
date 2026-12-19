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

namespace NoMercy.Database.Queries.Anime;

public abstract class AnimeGroupCounts
{
    public int Id { get; set; }
    public int TotalMovies { get; set; }
    public int TotalTvShows { get; set; }
    public int MoviesWithVideo { get; set; }
    public int TvShowsWithVideo { get; set; }

    // Posters of the titles inside, for the card of a group with no image of its own.
    public GroupPosterArt[] ItemPosters { get; set; } = [];

    /// <summary>The cards in the order of <paramref name="wanted"/>; an id with no card is left out.</summary>
    internal static List<T> InOrderOf<T>(List<int> wanted, List<T> cards)
        where T : AnimeGroupCounts
    {
        Dictionary<int, T> byId = cards.ToDictionary(card => card.Id);
        return [.. wanted.Where(byId.ContainsKey).Select(id => byId[id])];
    }
}
