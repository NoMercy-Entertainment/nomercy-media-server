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

using I18N.DotNet;
using NoMercy.Api.DTOs.Media.Components;
using NoMercy.Kit.Own;
using NoMercy.NmSystem.Extensions;
using NoMercy.Rune;

namespace NoMercy.Api.Components;

/// <summary>The kit views every Rune page of the server builds from the same card data.</summary>
public static class KitCards
{
    public static NMCard Card(CardData data)
    {
        NMCard card = new NMCard().WithTitle(data.Title).WithKind(data.Type);

        if (data.Link is not null)
            card = card.WithLink(data.Link.OriginalString);
        if (data.Poster is not null)
            card = card.WithPoster(data.Poster);
        if (data.Backdrop is not null)
            card = card.WithBackdrop(data.Backdrop);
        if (data.Logo is not null)
            card = card.WithLogo(data.Logo);
        if (data.ColorPalette is not null)
            card = card.WithColorPalette(data.ColorPalette);
        if (data.HaveItems is { } have)
            card = card.WithHaveItems(have);
        if (data.NumberOfItems is { } number)
            card = card.WithNumberOfItems(number);
        if (data.Subtitle is not null)
            card = card.WithSubtitle(data.Subtitle);
        if (!string.IsNullOrEmpty(data.Overview))
            card = card.WithOverview(data.Overview);

        return card;
    }

    public static NMHomeCard HomeCard(HomeCardData hero) =>
        new NMHomeCard()
            .WithTitle(hero.Title ?? string.Empty)
            .WithOverview(hero.Overview ?? string.Empty)
            .WithBackdrop(hero.Backdrop ?? string.Empty)
            .WithPoster(hero.Poster ?? string.Empty)
            .WithPosterIsTextless(hero.PosterIsTextless)
            .WithLogo(hero.Logo ?? string.Empty)
            .WithColorPalette(hero.ColorPalette)
            .WithLink(hero.Link?.OriginalString ?? string.Empty);

    /// <summary>The hero of a TV page on the title it starts on; the kit view follows the focus after that.</summary>
    public static NMHero Hero(HomeCardData hero) =>
        new NMHero()
            .WithTitle(hero.Title ?? string.Empty)
            .WithOverview(hero.Overview ?? string.Empty)
            .WithBackdrop(hero.Backdrop ?? string.Empty)
            .WithLogo(hero.Logo ?? string.Empty)
            .WithColorPalette(hero.ColorPalette);

    /// <summary>The words of a page in a language. English has an empty table: the key is the text.</summary>
    public static Translations Translations(string language, IEnumerable<string> words)
    {
        ILocalizer localizer = LocalizationHelper.CurrentLocalizer;

        return new()
        {
            Language = language,
            Texts = words
                .Select(key => (key, text: localizer.Localize(key)))
                .Where(word => word.text != word.key)
                .ToDictionary(word => word.key, word => word.text),
        };
    }
}
