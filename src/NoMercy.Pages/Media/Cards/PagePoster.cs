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

using Newtonsoft.Json;
using NoMercy.Database;
using NoMercy.Database.Queries.Anime;
using NoMercy.Database.Queries.Shared;
using NoMercy.NmSystem.Configuration;

namespace NoMercy.Pages.Media.Cards;

/// <summary>
/// One poster on a group card, with the keys today's group card sends: the stored path, its colors,
/// and a sized address for a client that cannot ask for a size.
/// </summary>
public sealed record PagePoster(
    [property: JsonProperty("src")] string Src,
    [property: JsonProperty("color_palette", NullValueHandling = NullValueHandling.Ignore)]
        PaletteColors? ColorPalette,
    [property: JsonProperty("color")] string? Color = null,
    [property: JsonProperty("backdrop", NullValueHandling = NullValueHandling.Ignore)]
        string? Backdrop = null
)
{
    // The card draws the poster small; the hero fills the screen width.
    public const int UrlWidth = 400;
    public const int BackdropUrlWidth = 1280;

    [JsonProperty("url")]
    public string? Url => Sized(Src, UrlWidth);

    [JsonProperty("backdrop_url", NullValueHandling = NullValueHandling.Ignore)]
    public string? BackdropUrl => Sized(Backdrop, BackdropUrlWidth);

    public static PagePoster From(GroupPosterArt art) =>
        new(art.Src, art.ColorPalette, art.Color, art.Backdrop);

    private static string? Sized(string? path, int width)
    {
        if (string.IsNullOrEmpty(path))
            return null;

        string site = ExternalServicesConfig.Current.AppBaseUrl.TrimEnd('/');

        return $"{site}/tmdb-images{path}?width={width}";
    }
}
