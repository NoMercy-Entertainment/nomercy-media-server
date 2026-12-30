// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using FlexLabs.EntityFrameworkCore.Upsert;
using Microsoft.EntityFrameworkCore;

namespace NoMercy.Database.Queries.Images;

public static class ImageEdits
{
    public static async Task<ICollection<Image>> StoreArtistImagesAsync(
        MediaContext context,
        IEnumerable<Image> images
    )
    {
        return await ArtistImages(context, images).RunAndReturnAsync();
    }

    public static Task UpsertArtistImagesAsync(MediaContext context, IEnumerable<Image> images) =>
        ArtistImages(context, images).RunAsync();

    private static UpsertCommandBuilder<Image> ArtistImages(
        MediaContext context,
        IEnumerable<Image> images
    )
    {
        return context
            .Images.UpsertRange(images)
            .On(image => new { image.FilePath, image.ArtistId })
            .WhenMatched(
                (stored, incoming) =>
                    new()
                    {
                        AspectRatio = incoming.AspectRatio,
                        Height = incoming.Height,
                        FilePath = incoming.FilePath,
                        Width = incoming.Width,
                        VoteCount = incoming.VoteCount,
                        ArtistId = incoming.ArtistId,
                        Type = incoming.Type,
                        Site = incoming.Site,
                    }
            );
    }

    public static async Task<ICollection<Image>> StoreReleaseImagesAsync(
        MediaContext context,
        IEnumerable<Image> images
    )
    {
        return await ReleaseImages(context, images).RunAndReturnAsync();
    }

    public static Task UpsertReleaseImagesAsync(MediaContext context, IEnumerable<Image> images) =>
        ReleaseImages(context, images).RunAsync();

    private static UpsertCommandBuilder<Image> ReleaseImages(
        MediaContext context,
        IEnumerable<Image> images
    )
    {
        return context
            .Images.UpsertRange(images)
            .On(image => new { image.FilePath, image.AlbumId })
            .WhenMatched(
                (stored, incoming) =>
                    new()
                    {
                        AspectRatio = incoming.AspectRatio,
                        Name = incoming.Name,
                        Height = incoming.Height,
                        FilePath = incoming.FilePath,
                        Width = incoming.Width,
                        VoteCount = incoming.VoteCount,
                        AlbumId = incoming.AlbumId,
                        Type = incoming.Type,
                        Site = incoming.Site,
                    }
            );
    }
}
