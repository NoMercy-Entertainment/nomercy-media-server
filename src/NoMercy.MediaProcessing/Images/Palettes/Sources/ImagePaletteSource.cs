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
using NoMercy.Database.Queries.Images;
using Image = NoMercy.Database.Models.Media.Image;

namespace NoMercy.MediaProcessing.Images.Palettes.Sources;

public class ImagePaletteSource()
    : PaletteSource<Image, int>("image", static (_, image, _, _) => ForImageAsync(image))
{
    private static Task<PaletteResult> ForImageAsync(Image image)
    {
        if (image.Site != PaletteBackfillQueries.TmdbImageSite || image.FilePath.EndsWith(".svg"))
            return Task.FromResult(PaletteResult.NoImage());

        string language = CultureInfo.CurrentCulture.TwoLetterISOLanguageName;
        bool languageOk = image.Iso6391 is null or "en" or "" || image.Iso6391 == language;
        if (!languageOk)
            return Task.FromResult(PaletteResult.NoImage());

        return PaletteArtwork.ForRemoteImageAsync("image", image.FilePath);
    }
}
