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

using NoMercy.Database.Models.People;
using NoMercy.Rune;

namespace NoMercy.Pages.Media.Cards;

/// <summary>The pages of a person on other sites, as buttons. The kit draws an id that starts with "link-" as a link.</summary>
public static class PersonLinks
{
    private const string Prefix = "link-";
    private const string CatalogPage = "https://www.themoviedb.org/person/";

    /// <summary>The page of the person on TMDB, then one button per site that has an id of them.</summary>
    public static IEnumerable<UiAction> Of(int id, TmdbPersonExternalIds? ids, Screen screen)
    {
        UiAction[] sites = [.. Sites(ids)];

        // Today's app shows no links at all for a person no other site knows.
        return (screen, sites.Length) switch
        {
            (Screen.Desktop, _) => [Catalog("TMDB", id), .. sites],
            (_, 0) => [],
            _ => [Catalog("The Movie Database", id), .. sites],
        };
    }

    public static Uri EditPage(int id) => new($"{CatalogPage}{id}/edit");

    private static UiAction Catalog(string name, int id) =>
        Link("tmdb", name, $"{CatalogPage}{id}");

    private static IEnumerable<UiAction> Sites(TmdbPersonExternalIds? ids) =>
        new (string Icon, string Name, string Address, string? Id)[]
        {
            ("facebook", "Facebook", "https://www.facebook.com/", ids?.FacebookId),
            ("twitter", "Twitter", "https://twitter.com/", ids?.TwitterId),
            ("instagram", "Instagram", "https://instagram.com/", ids?.InstagramId),
            ("youtube", "YouTube", "https://youtube.com/channel/", ids?.YoutubeId),
            ("tiktok", "TikTok", "https://tiktok.com/@", ids?.TikTokId),
            ("imdb", "IMDb", "https://www.imdb.com/name/", ids?.ImdbId),
            ("wikipedia", "Wikidata", "https://www.wikidata.org/wiki/", ids?.WikipediaId),
        }
            .Where(site => !string.IsNullOrEmpty(site.Id))
            .Select(site =>
                Link(
                    site.Icon,
                    site.Name,
                    site.Address + Uri.EscapeDataString(site.Id ?? string.Empty)
                )
            );

    private static UiAction Link(string icon, string name, string address) =>
        UiActions.Navigate(Prefix + icon, new Uri(address)) with
        {
            Title = Words.Verbatim(name),
            Icon = icon,
        };
}
