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

using NoMercy.Database.Models.Media;

namespace NoMercy.MediaProcessing.Segments;

/// <summary>Picks the segments that belong to one episode or movie.</summary>
internal static class SegmentOwner
{
    /// <summary>The segments of one episode, or of one movie when there is no episode.</summary>
    public static IEnumerable<ContentSegment> OwnedBy(
        this IEnumerable<ContentSegment> segments,
        int? episodeId,
        int? movieId
    ) =>
        segments.Where(segment =>
            episodeId switch
            {
                not null => segment.EpisodeId == episodeId,
                _ => segment.MovieId == movieId,
            }
        );
}
