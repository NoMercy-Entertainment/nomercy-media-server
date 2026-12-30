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

namespace NoMercy.Database.Queries.Music;

public static class TrackLyricsEdits
{
    public static Task<int> WriteAsync(
        MediaContext context,
        Guid trackId,
        (long Version, string Source, string Json) lyrics,
        CancellationToken ct
    ) =>
        context
            .Tracks.Where(track => track.Id == trackId && track.LyricsVersion == lyrics.Version)
            .ExecuteUpdateAsync(
                set =>
                    set.SetProperty(track => track._lyrics, lyrics.Json)
                        .SetProperty(track => track.LyricsSource, lyrics.Source)
                        .SetProperty(track => track.LyricsTiming, LyricsTimings.Generated)
                        .SetProperty(track => track.LyricsOffset, (int?)null)
                        .SetProperty(
                            track => track.LyricsVersion,
                            track => track.LyricsVersion + 1
                        ),
                ct
            );

    public static Task<int> ClearAsync(
        MediaContext context,
        Guid trackId,
        long expectedVersion,
        CancellationToken ct
    ) =>
        context
            .Tracks.Where(track => track.Id == trackId && track.LyricsVersion == expectedVersion)
            .ExecuteUpdateAsync(
                set =>
                    set.SetProperty(track => track._lyrics, (string?)null)
                        .SetProperty(track => track.LyricsSource, (string?)null)
                        .SetProperty(track => track.LyricsTiming, (string?)null)
                        .SetProperty(
                            track => track.LyricsVersion,
                            track => track.LyricsVersion + 1
                        ),
                ct
            );
}
