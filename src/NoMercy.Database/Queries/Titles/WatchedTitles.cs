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

using NoMercy.Database.Models.Users;

namespace NoMercy.Database.Queries.Titles;

/// <summary>The one rule for "this viewer has watched this title".</summary>
internal static class WatchedTitles
{
    /// <summary>The id of the title when the user watched it, else nothing; a show needs every episode with a file.</summary>
    public static IQueryable<int> Of(MediaContext context, Guid userId, bool isShow, int id)
    {
        IQueryable<WatchHistory> history = context.WatchHistory.Where(play =>
            play.UserId == userId
        );

        return isShow switch
        {
            true => context
                .Tvs.Where(show => show.Id == id)
                .Where(show => show.Episodes.Any(episode => episode.VideoFiles.Any()))
                .Where(show =>
                    show.Episodes.Where(episode => episode.VideoFiles.Any())
                        .All(episode => history.Any(play => play.EpisodeId == episode.Id))
                )
                .Select(show => show.Id),
            false => history.Where(play => play.MovieId == id).Select(_ => id),
        };
    }
}
