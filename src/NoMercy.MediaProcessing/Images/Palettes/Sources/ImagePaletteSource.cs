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

using System.Globalization;
using Microsoft.EntityFrameworkCore;
using NoMercy.Database;
using Image = NoMercy.Database.Models.Media.Image;

namespace NoMercy.MediaProcessing.Images.Palettes.Sources;

public class ImagePaletteSource : IPaletteSource
{
    private const string TmdbImageSite = "https://image.tmdb.org/t/p/";

    // The colors come from a 128 pixel copy, so a small TMDB size gives the same palette.
    private const string TmdbPaletteSize = "w342";

    public string EntityType => "image";

    /// <summary>Where the picture of this row is downloaded to read its colors.</summary>
    public static string PictureUrl(Image image) =>
        $"{TmdbImageSite}{TmdbPaletteSize}/{image.FilePath.TrimStart('/')}";

    public async Task<string?> CurrentPaletteAsync(
        MediaContext db,
        string entityId,
        CancellationToken ct
    )
    {
        int id = int.Parse(entityId);
        return await db
            .Images.Where(i => i.Id == id)
            .Select(i => i._colorPalette)
            .FirstOrDefaultAsync(ct);
    }

    public async Task<PaletteResult> GenerateAsync(
        MediaContext db,
        string entityId,
        CancellationToken ct
    )
    {
        int id = int.Parse(entityId);
        Image? image = await db.Images.FirstOrDefaultAsync(i => i.Id == id, ct);
        if (image is null)
            return PaletteResult.NoImage();

        // Guard: only TMDB-hosted images, no SVGs, and matching language
        if (image.Site != TmdbImageSite)
            return PaletteResult.NoImage();
        if (image.FilePath.EndsWith(".svg"))
            return PaletteResult.NoImage();

        string lang = CultureInfo.CurrentCulture.TwoLetterISOLanguageName;
        bool languageOk =
            image.Iso6391 is null
            || image.Iso6391 == "en"
            || image.Iso6391 == ""
            || image.Iso6391 == lang;
        if (!languageOk)
            return PaletteResult.NoImage();

        // Not stored: tens of thousands of pictures would otherwise fill the image cache.
        string json = await MovieDbImageManager.ColorPalette(
            "image",
            PictureUrl(image),
            download: false
        );
        return string.IsNullOrWhiteSpace(json)
            ? PaletteResult.NoImage()
            : PaletteResult.Success(json);
    }

    public async Task PersistAsync(
        MediaContext db,
        string entityId,
        string json,
        CancellationToken ct
    )
    {
        int id = int.Parse(entityId);
        await db
            .Images.Where(i => i.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(i => i._colorPalette, json), ct);
    }
}
