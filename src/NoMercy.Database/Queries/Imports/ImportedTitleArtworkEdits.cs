// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using System.Linq.Expressions;
using NoMercy.Database.Models.Media;

namespace NoMercy.Database.Queries.Imports;

public static class ImportedTitleArtworkEdits
{
    private static readonly Expression<Func<Image, Image, Image>> ShowImage = CopyImage(
        nameof(Image.TvId)
    );
    private static readonly Expression<Func<Image, Image, Image>> MovieImage = CopyImage(
        nameof(Image.MovieId)
    );
    private static readonly Expression<Func<Image, Image, Image>> SeasonImage = CopyImage(
        nameof(Image.SeasonId)
    );
    private static readonly Expression<Func<Image, Image, Image>> EpisodeImage = CopyImage(
        nameof(Image.EpisodeId)
    );
    private static readonly Expression<Func<Image, Image, Image>> CollectionImage = CopyImage(
        nameof(Image.CollectionId)
    );
    private static readonly Expression<Func<Image, Image, Image>> PersonImage = CopyImage(
        nameof(Image.PersonId)
    );
    private static readonly Expression<Func<Media, Media, Media>> ShowVideo = CopyVideo(
        nameof(Media.TvId)
    );
    private static readonly Expression<Func<Media, Media, Media>> MovieVideo = CopyVideo(
        nameof(Media.MovieId)
    );

    public static Task StoreShowImagesAsync(MediaContext context, IEnumerable<Image> images) =>
        ImportRowUpserts.StoreAsync(
            context.Images,
            images.ToArray(),
            image => new { image.FilePath, image.TvId },
            ShowImage
        );

    public static Task StoreMovieImagesAsync(MediaContext context, IEnumerable<Image> images) =>
        ImportRowUpserts.StoreAsync(
            context.Images,
            images,
            image => new { image.FilePath, image.MovieId },
            MovieImage
        );

    public static Task StoreSeasonImagesAsync(MediaContext context, IEnumerable<Image> images) =>
        ImportRowUpserts.StoreAsync(
            context.Images,
            images.ToArray(),
            image => new { image.FilePath, image.SeasonId },
            SeasonImage
        );

    public static Task StoreEpisodeImagesAsync(MediaContext context, List<Image> images) =>
        ImportRowUpserts.StoreAsync(
            context.Images,
            images.ToArray(),
            image => new { image.FilePath, image.EpisodeId },
            EpisodeImage
        );

    public static Task StoreCollectionImagesAsync(
        MediaContext context,
        IEnumerable<Image> images
    ) =>
        ImportRowUpserts.StoreAsync(
            context.Images,
            images,
            image => new { image.FilePath, image.CollectionId },
            CollectionImage
        );

    public static Task StorePersonImagesAsync(MediaContext context, IEnumerable<Image> images) =>
        ImportRowUpserts.StoreAsync(
            context.Images,
            images.ToArray(),
            image => new { image.FilePath, image.PersonId },
            PersonImage
        );

    public static Task StoreShowVideosAsync(MediaContext context, IEnumerable<Media> videos) =>
        ImportRowUpserts.StoreAsync(
            context.Medias,
            videos.ToArray(),
            video => new { video.Src, video.TvId },
            ShowVideo
        );

    public static Task StoreMovieVideosAsync(MediaContext context, IEnumerable<Media> videos) =>
        ImportRowUpserts.StoreAsync(
            context.Medias,
            videos,
            video => new { video.Src, video.MovieId },
            MovieVideo
        );

    private static Expression<Func<Image, Image, Image>> CopyImage(string owner) =>
        ImportRowUpserts.Copy<Image>(
            nameof(Image.AspectRatio),
            nameof(Image.FilePath),
            nameof(Image.Height),
            nameof(Image.Iso6391),
            nameof(Image.Site),
            nameof(Image.VoteAverage),
            nameof(Image.VoteCount),
            nameof(Image.Width),
            nameof(Image.Type),
            owner
        );

    private static Expression<Func<Media, Media, Media>> CopyVideo(string owner) =>
        ImportRowUpserts.Copy<Media>(
            nameof(Media.Src),
            nameof(Media.Iso6391),
            nameof(Media.Type),
            owner,
            nameof(Media.Name),
            nameof(Media.Site),
            nameof(Media.Size)
        );
}
