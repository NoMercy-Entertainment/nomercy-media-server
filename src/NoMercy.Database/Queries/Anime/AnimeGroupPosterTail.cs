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

namespace NoMercy.Database.Queries.Anime;

internal sealed record AnimeGroupPosterTail(
    Dictionary<int, int> TvWithVideo,
    Dictionary<int, int> MovieWithVideo,
    Dictionary<int, GroupPosterArt[]> Posters
)
{
    /// <summary>
    /// The "with video" counts and the card posters of the playable poster
    /// rows of a group kind (demographic, season or theme).
    /// </summary>
    internal static async Task<AnimeGroupPosterTail> BuildAsync(
        MediaContext context,
        List<GroupPosterRow> tvRows,
        List<GroupPosterRow> movieRows,
        CancellationToken ct
    )
    {
        Dictionary<int, int> tvWithVideo = tvRows
            .GroupBy(row => row.GroupId)
            .ToDictionary(group => group.Key, group => group.Count());
        Dictionary<int, int> movieWithVideo = movieRows
            .GroupBy(row => row.GroupId)
            .ToDictionary(group => group.Key, group => group.Count());

        List<GroupPosterRow> posterRows = await GroupItemPosters.WithTextlessPostersAsync(
            context,
            tvRows,
            movieRows,
            ct
        );

        return new AnimeGroupPosterTail(
            tvWithVideo,
            movieWithVideo,
            await GroupItemPosters.PickWithPalettesAsync(context, posterRows, ct)
        );
    }
}
