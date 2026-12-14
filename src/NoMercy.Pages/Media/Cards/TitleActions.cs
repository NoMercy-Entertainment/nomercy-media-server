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

using NoMercy.Kit.Own;
using NoMercy.Rune;

namespace NoMercy.Pages.Media.Cards;

/// <summary>The buttons a movie or show card offers. Each writes to the title's own address, as today's web client does.</summary>
public static class TitleActions
{
    public const string FavoriteTitle = "Favorite";
    public const string WatchListTitle = "Watch list";

    public static UiAction Like(Uri link, bool isLiked) =>
        Write("like", link, "value", true)
            .WithTitle(FavoriteTitle)
            .WithIcon("heart")
            .AsToggle(isLiked, Write("like", link, "value", false));

    public static UiAction WatchList(Uri link, bool isOnList) =>
        Write("watch-list", link, "add", true)
            .WithTitle(WatchListTitle)
            .WithIcon("bookmark")
            .AsToggle(isOnList, Write("watch-list", link, "add", false));

    // The route of the action is its id, as on the title's own address.
    private static UiAction Write(string id, Uri link, string field, bool value) =>
        UiActions.Request(
            id,
            HttpMethod.Post,
            new Uri($"{link.OriginalString}/{id}", UriKind.Relative),
            new Dictionary<string, bool> { [field] = value }
        );
}
