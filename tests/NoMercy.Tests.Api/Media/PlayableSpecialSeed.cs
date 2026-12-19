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
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.TvShows;

namespace NoMercy.Tests.Api.Media;

/// <summary>Rows for a special that holds one movie with a file in a library folder.</summary>
internal static class PlayableSpecialSeed
{
    public static object[] Rows(string title, int movieId)
    {
        Ulid specialId = Ulid.NewUlid();
        return
        [
            new Special
            {
                Id = specialId,
                Title = title,
                TitleSort = title.ToLowerInvariant(),
            },
            new SpecialItem { SpecialId = specialId, MovieId = movieId },
            new Movie { Id = movieId, Title = $"{title} Movie" },
            new VideoFile
            {
                MovieId = movieId,
                Folder = "/Specials/Made Up",
                Filename = $"{movieId}.mkv",
                Share = "local",
            },
        ];
    }
}
