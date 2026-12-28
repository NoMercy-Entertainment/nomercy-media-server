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
using NoMercy.NmSystem.Domain;
using NoMercy.Rune;

namespace NoMercy.Pages.Media.Cards;

/// <summary>The hero of a collection or a special, built from the same parts as the hero of a title.</summary>
public static class TitleSetView
{
    /// <summary>The picture, logo and overview of the set as a TV page draws them.</summary>
    public static NMHero ToBigPicture(this TitleSetHead head) =>
        KitCards.Hero(HeroCard.From(PageCard.From(head.Card)));

    /// <param name="managerItems">What the account may do with the record; empty for a viewer</param>
    public static NMInfoHero ToInfoHero(
        this TitleSetHead head,
        Screen screen,
        UiAction[] managerItems
    )
    {
        PageCard card = PageCard.From(head.Card);
        Uri link = new(card.Link, UriKind.Relative);
        UiAction play = PlayFor(screen, card, link);

        NMInfoHero view = screen switch
        {
            Screen.Tv => new NMInfoHero().WithControls(
                play,
                HeroParts.TvWatchList(link, head.OnWatchList)
            ),
            _ => HeroParts
                .Pictured(
                    card,
                    card.Backdrop,
                    HeroParts.PosterLink(screen, card, card.HaveItems > 0)
                )
                .WithInfo(InfoItems(card, head.Facts, screen))
                .WithControls([
                    play,
                    .. TrailerFor(screen, link),
                    TitleActions.Share(link),
                    TitleActions.Like(link, head.Liked),
                    .. HeroParts.ListButtons(screen, link, head.OnWatchList, [], managerItems),
                ]),
        };

        return view.WithShows(card.Shows);
    }

    // Today's phone app has a trailer button on a set too; it reads "Unavailable" when none is found.
    private static UiAction[] TrailerFor(Screen screen, Uri link) =>
        screen switch
        {
            Screen.Desktop => [],
            _ => [TitleActions.Trailer(link)],
        };

    // Only the desktop page says that it cannot play with an icon of its own.
    private static UiAction PlayFor(Screen screen, PageCard card, Uri link) =>
        (screen, card.HaveItems) switch
        {
            (_, > 0) => TitleActions.Play(link, available: true, nextUp: null),
            (Screen.Desktop, _) => TitleActions.Play(link, available: false, nextUp: null),
            _ => TitleActions.Unavailable(link),
        };

    private static IEnumerable<IComponent?> InfoItems(
        PageCard card,
        TitleSetFacts facts,
        Screen screen
    ) =>
        [
            NMFacts.From(HeroFactsOf(card, facts, screen)),
            NMOverview.From(card.Overview),
            GenresOf(facts, screen),
            KeywordsOf(facts, screen),
            screen switch
            {
                Screen.Desktop => NMCredit.From(InfoHeroView.CreditLine),
                _ => null,
            },
        ];

    // Today's desktop page of a set shows its genres as chips; the other screens as a titled row.
    private static NMTags? GenresOf(TitleSetFacts facts, Screen screen)
    {
        NMTags? genres = NMTags.From(
            new TagList(TagKind.Genre, [.. facts.Genres.Select(HeroParts.ToGenreLink)])
        );

        return screen switch
        {
            Screen.Desktop => genres?.WithLayout(TagsLayout.Chips),
            _ => genres,
        };
    }

    // Today's phone app lists the keywords under the genres; the desktop page of a set has none.
    private static NMTags? KeywordsOf(TitleSetFacts facts, Screen screen) =>
        screen switch
        {
            Screen.Phone or Screen.Tablet => NMTags.From(
                new TagList(TagKind.Keyword, [.. facts.Keywords.Select(HeroParts.ToTag)])
            ),
            _ => null,
        };

    // Today's pages show no vote of a set; 0 is "no vote" and draws nothing.
    private static HeroFacts HeroFactsOf(PageCard card, TitleSetFacts facts, Screen screen) =>
        new(
            Year: facts.FirstYear ?? 0,
            DurationSeconds: screen switch
            {
                Screen.Desktop => facts.DurationSeconds,
                _ => facts.AppSeconds,
            },
            VoteAverage: 0,
            Certification: CertificationOf(card, facts, screen),
            Have: card.HaveItems,
            Total: card.NumberOfItems,
            LastYear: facts.LastYear
        );

    // Today's app rates a special only with a rating of the viewer's own country; its desktop page takes any.
    private static string? CertificationOf(PageCard card, TitleSetFacts facts, Screen screen) =>
        (screen, card.Kind, facts.IsRatedHere) switch
        {
            (Screen.Desktop, _, _) => facts.Certification,
            (_, MediaTypes.SpecialMediaType, false) => null,
            _ => facts.Certification,
        };
}
