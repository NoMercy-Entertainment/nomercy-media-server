// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using ImageMagick;
using NoMercy.NmSystem.Information;
using NoMercy.Storage;
using NoMercy.Storage.Drivers.Local;

namespace NoMercy.MediaProcessing.Images.Palettes.Sources;

internal static class PaletteArtwork
{
    private const string Cover = "cover";
    private const string Poster = "poster";
    private const string Backdrop = "backdrop";
    private static readonly IStorageDriver LocalFiles = new LocalStorageDriver();

    internal static async Task<PaletteResult> ForPosterAndBackdropAsync(
        string? poster,
        string? backdrop
    )
    {
        if (poster is null && backdrop is null)
            return PaletteResult.NoImage();

        string json = await MovieDbImageManager.MultiColorPalette([
            new(Poster, poster),
            new(Backdrop, backdrop),
        ]);
        return FromJson(json);
    }

    internal static async Task<PaletteResult> ForRemoteImageAsync(string type, string? path)
    {
        if (path is null)
            return PaletteResult.NoImage();

        return FromJson(await MovieDbImageManager.ColorPalette(type, path));
    }

    internal static async Task<PaletteResult> ForCachedCoverAsync(string? cover)
    {
        if (LocalCoverPath(cover) is not { } path)
            return PaletteResult.NoImage();

        return FromJson(await CoverArtImageManagerManager.ColorPalette(Cover, new(path)));
    }

    internal static async Task<PaletteResult> ForLocalCoverAsync(
        string? cover,
        CancellationToken ct
    )
    {
        if (LocalCoverPath(cover) is not { } path)
            return PaletteResult.NoImage();

        using MagickImage image = new();
        await image.ReadAsync(path, ct);
        return PaletteResult.Success(
            BaseImageManager.GenerateColorPalette([new() { Key = Cover, ImageData = image }])
        );
    }

    private static string? LocalCoverPath(string? cover)
    {
        if (cover is null)
            return null;

        string path = AppFiles.MusicImagesPath + cover;
        if (!LocalFiles.FileExists(path))
            return null;

        return path;
    }

    private static PaletteResult FromJson(string json) =>
        string.IsNullOrWhiteSpace(json) switch
        {
            true => PaletteResult.NoImage(),
            false => PaletteResult.Success(json),
        };
}
