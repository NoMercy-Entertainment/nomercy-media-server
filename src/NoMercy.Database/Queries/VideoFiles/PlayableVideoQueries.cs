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

namespace NoMercy.Database.Queries.VideoFiles;

public static class PlayableVideoQueries
{
    public static Task<bool> HasMovieAsync(
        MediaContext context,
        int mediaId,
        CancellationToken ct
    ) => context.VideoFiles.AsNoTracking().AnyAsync(file => file.MovieId == mediaId, ct);

    public static Task<bool> HasShowAsync(
        MediaContext context,
        int mediaId,
        CancellationToken ct
    ) =>
        context
            .VideoFiles.AsNoTracking()
            .AnyAsync(file => file.Episode != null && file.Episode.TvId == mediaId, ct);
}
