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

using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Queries.Overview;
using NoMercy.Database.Viewers;

namespace NoMercy.Database.Queries.Titles;

/// <summary>The blocks of one special page: movies and single episodes, picked by hand.</summary>
public sealed class SpecialInfoQueries(ViewerContexts contexts) : TitleSetQueries(contexts)
{
    // A special holds many titles, so each gives its two best, as today.
    protected override int PicturesPerTitle => 2;

    protected override int? PeoplePerTitle => 15;

    protected override TitleSet? SetOf(MediaContext context, string id)
    {
        if (!Ulid.TryParse(id, out Ulid key))
            return null;

        IQueryable<Special> special = context.Specials.Where(row => row.Id == key);
        IQueryable<SpecialItem> items = special.SelectMany(row => row.Items);
        IQueryable<int?> movies = items.Select(item => item.MovieId);
        IQueryable<int?> episodes = items.Select(item => item.EpisodeId);
        IQueryable<int> shows = items
            .Where(item => item.EpisodeId != null)
            .Select(item => item.Episode!.TvId);

        return new()
        {
            Card = special.AsCards(OverviewBricks.HasPlacedFile),
            Movies = context.Movies.Where(movie => movies.Contains(movie.Id)),
            Shows = context.Tvs.Where(show => shows.Contains(show.Id)),
            Episodes = context.Episodes.Where(episode => episodes.Contains(episode.Id)),
            Likes = special.SelectMany(row => row.SpecialUser).Select(like => like.UserId),
            Watchers = context
                .WatchListItems.Where(item => item.SpecialId == key)
                .Select(item => item.UserId),
        };
    }
}
