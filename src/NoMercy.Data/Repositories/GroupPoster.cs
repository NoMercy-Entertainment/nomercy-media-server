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
using NoMercy.Notifications.Push;

namespace NoMercy.Data.Repositories;

/// <summary>
/// A poster on a group card: its path, the one color the card draws with
/// (<see cref="CardColor.Pick"/>), and, for a poster that can be in front,
/// the palette its loading gradient needs.
/// </summary>
public record GroupPoster(
    [property: JsonProperty("src")] string Src,
    [property: JsonProperty("color_palette", NullValueHandling = NullValueHandling.Ignore)]
        PaletteColors? ColorPalette,
    [property: JsonProperty("color")] string? Color = null,
    [property: JsonProperty("backdrop", NullValueHandling = NullValueHandling.Ignore)]
        string? Backdrop = null
)
{
    // The card draws the poster small, and the client cannot ask for a size.
    public const int UrlWidth = 400;

    // The hero fills the screen width, so it needs a larger size than a poster.
    public const int BackdropUrlWidth = 1280;

    /// <summary>
    /// The poster as a loadable image URL, so a client needs no image host of
    /// its own. An image the server stores itself (a music cover) sets its own.
    /// </summary>
    [JsonProperty("url")]
    public string? Url { get; init; } = PushArtworkUrl.Build(Src, UrlWidth);

    /// <summary>The backdrop as a loadable image URL, for the posters that can fill the hero.</summary>
    [JsonProperty("backdrop_url", NullValueHandling = NullValueHandling.Ignore)]
    public string? BackdropUrl =>
        Backdrop switch
        {
            null => null,
            _ => PushArtworkUrl.Build(Backdrop, BackdropUrlWidth),
        };

    public static GroupPoster Of(GroupPosterArt art) =>
        new(art.Src, art.ColorPalette, art.Color, art.Backdrop);

    public static Dictionary<int, GroupPoster[]> Of(Dictionary<int, GroupPosterArt[]> groups) =>
        groups.ToDictionary(group => group.Key, group => group.Value.Select(Of).ToArray());
}
