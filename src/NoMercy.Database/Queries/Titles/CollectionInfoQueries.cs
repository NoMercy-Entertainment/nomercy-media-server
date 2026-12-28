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

using NoMercy.Database.Models.Movies;
using NoMercy.Database.Queries.Overview;
using NoMercy.Database.Viewers;

namespace NoMercy.Database.Queries.Titles;

/// <summary>The blocks of one collection page: the movies of one series.</summary>
public sealed class CollectionInfoQueries(ViewerContexts contexts) : TitleSetQueries(contexts)
{
    protected override int PicturesPerTitle => int.MaxValue;
    protected override bool AveragesLength => true;
    protected override bool ListsKeywords => true;

    protected override TitleSet? SetOf(MediaContext context, string id)
    {
        if (!int.TryParse(id, out int key))
            return null;

        IQueryable<Collection> collection = context.Collections.Where(row => row.Id == key);
        IQueryable<int> movies = collection
            .SelectMany(row => row.CollectionMovies)
            .Select(link => link.MovieId);

        return new()
        {
            Card = collection.AsCards(Viewer.Language),
            Movies = context.Movies.Where(movie => movies.Contains(movie.Id)),
            Shows = context.Tvs.Where(_ => false),
            Episodes = context.Episodes.Where(_ => false),
            Likes = collection.SelectMany(row => row.CollectionUser).Select(like => like.UserId),
            Watchers = context
                .WatchListItems.Where(item => item.CollectionId == key)
                .Select(item => item.UserId),
        };
    }
}
