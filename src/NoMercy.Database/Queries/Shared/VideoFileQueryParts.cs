// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using NoMercy.Database.Models.Media;

namespace NoMercy.Database.Queries.Shared;

internal static class VideoFileQueryParts
{
    internal static IQueryable<VideoFile> ForEpisodeIds(
        this IQueryable<VideoFile> files,
        IReadOnlyList<int> episodeIds
    ) => files.Where(file => file.EpisodeId != null && episodeIds.Contains(file.EpisodeId.Value));

    internal static IQueryable<VideoFile> ForMovieId(
        this IQueryable<VideoFile> files,
        int movieId
    ) => files.Where(file => file.MovieId == movieId);
}
