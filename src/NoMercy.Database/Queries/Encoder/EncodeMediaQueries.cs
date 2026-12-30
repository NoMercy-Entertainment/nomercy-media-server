// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using Microsoft.EntityFrameworkCore;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Queries.Shared;

namespace NoMercy.Database.Queries.Encoder;

public static class EncodeMediaQueries
{
    public static Task<bool> HasMovieVideoFileAsync(
        this MediaContext context,
        int mediaId,
        CancellationToken ct = default
    ) => context.VideoFiles.AsNoTracking().ForMovieId(mediaId).AnyAsync(ct);

    public static Task<bool> HasEpisodeVideoFileAsync(
        this MediaContext context,
        int mediaId,
        CancellationToken ct = default
    ) => context.VideoFiles.AsNoTracking().AnyAsync(file => file.EpisodeId == mediaId, ct);

    public static Task<Movie?> FindMovieForEncodeAsync(
        this MediaContext context,
        int movieId,
        CancellationToken ct = default
    ) => context.Movies.IgnoreQueryFilters().FirstOrDefaultAsync(movie => movie.Id == movieId, ct);

    public static Task<Episode?> FindEpisodeForEncodeAsync(
        this MediaContext context,
        int episodeId,
        CancellationToken ct = default
    ) =>
        context
            .Episodes.Include(episode => episode.Tv)
            .FirstOrDefaultAsync(episode => episode.Id == episodeId, ct);
}
