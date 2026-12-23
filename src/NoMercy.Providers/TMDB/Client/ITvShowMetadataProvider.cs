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

using NoMercy.Providers.TMDB.Models.Season;
using NoMercy.Providers.TMDB.Models.TV;

namespace NoMercy.Providers.TMDB.Client;

public interface ITvShowMetadataProvider
{
    Task<TmdbTvShowAppends?> GetTvShowAsync(
        int id,
        string language,
        CancellationToken ct = default
    );
    Task<TmdbTvShowDetails?> GetTvShowDetailsAsync(int id, CancellationToken ct = default);
    Task<TmdbSeasonDetails?> GetSeasonAsync(
        int showId,
        int seasonNumber,
        string language,
        CancellationToken ct = default
    );
}
