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

using NoMercy.Database.Queries.Anime;
using NoMercy.Database.Queries.Shared;
using NoMercy.Kit;
using NoMercy.NmSystem.Configuration;

namespace NoMercy.Pages.Media.Cards;

/// <summary>
/// One poster on a group card, with the keys today's group card sends: the stored path, its colors,
/// and a sized address for a client that cannot ask for a size.
/// </summary>
public static class PagePoster
{
    // The card draws the poster small; the hero fills the screen width.
    public const int UrlWidth = 400;
    public const int BackdropUrlWidth = 1280;

    public static ItemPoster From(GroupPosterArt art) =>
        new()
        {
            Src = art.Src,
            Color = art.Color,
            ColorPalette = KitPalette.Of(art.ColorPalette),
            Url = Sized(art.Src, UrlWidth),
            Backdrop = art.Backdrop,
            BackdropUrl = Sized(art.Backdrop, BackdropUrlWidth),
        };

    private static string? Sized(string? path, int width)
    {
        if (string.IsNullOrEmpty(path))
            return null;

        string site = ExternalServicesConfig.Current.AppBaseUrl.TrimEnd('/');

        return $"{site}/tmdb-images{path}?width={width}";
    }
}
