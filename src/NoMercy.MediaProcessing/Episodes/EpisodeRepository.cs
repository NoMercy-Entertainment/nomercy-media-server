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

using NoMercy.Database;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Queries.Imports;
using NoMercy.Database.Queries.TvShows;

namespace NoMercy.MediaProcessing.Episodes;

public class EpisodeRepository(MediaContext context) : IEpisodeRepository
{
    public Task StoreEpisodes(IEnumerable<Episode> episodes) =>
        EpisodeImportEdits.StoreEpisodes(context, episodes);

    public Task StoreEpisodeTranslations(List<Translation> translations)
    {
        int[] episodeIds = EpisodeImportQueries.ExistingIds(context, id =>
            translations.Any(row => row.EpisodeId == id)
        );
        List<Translation> matching =
        [
            .. translations.Where(row => row.EpisodeId is int id && episodeIds.Contains(id)),
        ];
        return ImportedTranslationEdits.StoreEpisodeAsync(context, matching);
    }

    public Task StoreEpisodeImages(IEnumerable<Image> images)
    {
        int[] episodeIds = EpisodeImportQueries.ExistingIds(context, id =>
            images.Any(row => row.EpisodeId == id)
        );
        List<Image> matching =
        [
            .. images.Where(row => row.EpisodeId is int id && episodeIds.Contains(id)),
        ];
        if (matching.Count == 0)
            return Task.CompletedTask;

        return ImportedTitleArtworkEdits.StoreEpisodeImagesAsync(context, matching);
    }
}
