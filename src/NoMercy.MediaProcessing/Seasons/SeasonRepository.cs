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

namespace NoMercy.MediaProcessing.Seasons;

public class SeasonRepository(MediaContext context) : ISeasonRepository
{
    public Task StoreAsync(IEnumerable<Season> seasons) =>
        SeasonImportEdits.StoreAsync(context, seasons);

    public Task UpdateAsync(Season season) => SeasonImportEdits.UpdateAsync(context, season);

    public Task StoreTranslationsAsync(IEnumerable<Translation> translations) =>
        ImportedTranslationEdits.StoreSeasonAsync(context, translations);

    public Task StoreImagesAsync(IEnumerable<Image> images) =>
        ImportedTitleArtworkEdits.StoreSeasonImagesAsync(context, images);

    public async Task<bool> RemoveSeasonAsync(int seasonId) =>
        await SeasonImportEdits.RemoveSeasonAsync(context, seasonId);
}
