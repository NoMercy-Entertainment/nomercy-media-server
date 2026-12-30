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
using NoMercy.Database.Models.Music;
using NoMercy.Database.Queries.Images;
using NoMercy.Database.Queries.Music;

namespace NoMercy.MediaProcessing.Images;

public class ImageRepository(MediaContext context) : IImageRepository
{
    public async Task<ICollection<Image>> StoreArtistImages(
        IEnumerable<Image> images,
        Artist dbArtist
    ) => await ImageEdits.StoreArtistImagesAsync(context, images);

    public async Task<ICollection<Image>> StoreReleaseImages(IEnumerable<Image> images) =>
        await ImageEdits.StoreReleaseImagesAsync(context, images);

    public Task<ReleaseGroup> GetReleaseImages(Guid id) =>
        MusicArtworkQueries.FindReleaseGroupWithAlbumsAsync(context, id);

    public Task CommitReleaseChanges()
    {
        return context.SaveChangesAsync();
    }
}
