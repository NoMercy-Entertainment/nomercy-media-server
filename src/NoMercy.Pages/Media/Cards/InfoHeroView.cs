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

using NoMercy.Database.Queries.Titles;
using NoMercy.Kit.Own;
using NoMercy.Rune;

namespace NoMercy.Pages.Media.Cards;

/// <summary>The hero of an info page: each part is built from one piece of the row.</summary>
public static class InfoHeroView
{
    public static NMInfoHero ToInfoHero(this InfoHeroRow hero)
    {
        PageCard card = PageCard.From(hero.Title);
        Uri link = new(card.Link, UriKind.Relative);

        return new NMInfoHero()
            .WithBackdrop(NMBackdrop.From(card.Backdrop))
            .WithLogo(NMLogo.From(card.Logo))
            .WithPoster(KitCards.Card(card))
            .WithTitle(NMTitle.From(card.Title))
            .WithControls(
                TitleActions.Like(link, hero.Liked),
                TitleActions.WatchList(link, hero.OnWatchList)
            )
            .WithInfo(InfoItems(card, hero.Facts));
    }

    // Facts, then the overview, then one tag list per kind, in the order of the enum.
    private static IEnumerable<IComponent?> InfoItems(PageCard card, TitleHeadFacts facts) =>
        [
            NMFacts.From(facts.ToHeroFacts()),
            NMOverview.From(card.Overview),
            .. Enum.GetValues<TagKind>().Select(kind => NMTags.From(facts.ToTagList(kind))),
        ];

    public static HeroFacts ToHeroFacts(this TitleHeadFacts facts) =>
        new(facts.Year, facts.DurationSeconds, facts.VoteAverage, facts.Certification);

    public static TagList ToTagList(this TitleHeadFacts facts, TagKind kind) =>
        new(kind, [.. TagsOf(facts, kind)]);

    private static IEnumerable<Tag> TagsOf(TitleHeadFacts facts, TagKind kind) =>
        kind switch
        {
            TagKind.Genre => facts.Genres.Select(Plain),
            TagKind.Keyword => facts.Keywords.Select(Plain),
            TagKind.Company => facts.Companies.Select(Plain),
            TagKind.Network => facts.Networks.Select(Plain),
            TagKind.Creator => facts.Creators.Select(creator =>
                Plain(creator) with
                {
                    Link = $"/person/{creator.Id}",
                }
            ),
            TagKind.Provider => facts.Providers.Select(provider => new Tag(
                provider.ProviderId,
                provider.Name,
                provider.Logo,
                provider.Link
            )),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };

    private static Tag Plain(HeadTag tag) => new(tag.Id, tag.Name, tag.Image);
}
