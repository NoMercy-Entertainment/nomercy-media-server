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

using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.TvShows;

namespace NoMercy.Database.Queries.TvShows;

/// <summary>What makes an episode count as playable.</summary>
internal static class EpisodeBricks
{
    public static readonly Expression<Func<VideoFile, bool>> IsPlaced = file => file.Folder != null;

    public static IQueryable<Episode> WithSeason(this IQueryable<Episode> episodes) =>
        episodes.Include(episode => episode.Season);

    /// <summary>An episode counts when a file of its own, or a multi-episode file that spans it, can play.</summary>
    public static readonly Expression<Func<Episode, bool>> CanPlay = episode =>
        episode.SeasonNumber > 0
        && (
            episode.VideoFiles.AsQueryable().Any(IsPlaced)
            || episode.Tv.Episodes.Any(first =>
                first.SeasonNumber == episode.SeasonNumber
                && first
                    .VideoFiles.AsQueryable()
                    .Where(IsPlaced)
                    .Any(span =>
                        span.LastEpisodeNumber >= episode.EpisodeNumber
                        && first.EpisodeNumber <= episode.EpisodeNumber
                    )
            )
        );
}
