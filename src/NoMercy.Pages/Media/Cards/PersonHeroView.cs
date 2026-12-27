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

using NoMercy.Database.Queries.People;
using NoMercy.Kit.Own;
using NoMercy.Pages.Texts;
using NoMercy.Rune;

namespace NoMercy.Pages.Media.Cards;

public static class PersonHeroView
{
    public const string KnownForTitle = "person.known_for";
    public const string BiographyTitle = "library.base.biography";

    private const string DeathMark = " †";

    /// <summary>The name, biography and best known picture of the person as a TV page draws them.</summary>
    public static NMHero ToBigPicture(this PersonTitles titles)
    {
        PageCard card = PageCard.From(titles.Person.Facts);
        string mark = titles.Person.Facts.DeathDay switch
        {
            null => string.Empty,
            _ => DeathMark,
        };

        return KitCards.Hero(
            HeroCard.From(card with { Title = card.Title + mark, Backdrop = BackdropOf(titles) })
        );
    }

    // A desktop names the biography; on a phone and a tablet the text stands alone, as in today's app.
    [Words(BiographyTitle)]
    private static NMOverview BiographyOf(PersonFacts facts, Screen screen)
    {
        NMOverview biography = NMOverview.From(facts.Biography);

        return screen switch
        {
            Screen.Desktop => biography.WithTitle(BiographyTitle),
            _ => biography,
        };
    }

    public static NMInfoHero ToInfoHero(this PersonTitles titles, Screen screen, ViewerTexts texts)
    {
        PersonFacts facts = titles.Person.Facts;
        PageCard card = PageCard.From(facts);

        return HeroParts
            .Pictured(card, BackdropOf(titles))
            .WithLayout(InfoHeroLayout.Person)
            .WithPictures(titles.Person.Pictures)
            .WithIsDead(facts.DeathDay is not null)
            .WithControls([.. ControlsOf(facts, card, screen)])
            .WithInfo([.. titles.Person.ToDetails(screen, texts), BiographyOf(facts, screen)])
            .WithExtra(titles.ToWork(screen))
            .WithShows(card.Shows);
    }

    // No heart: the server has no like route for a person. Today's app has no menu either.
    private static IEnumerable<UiAction> ControlsOf(PersonFacts facts, PageCard card, Screen screen)
    {
        IEnumerable<UiAction> shared =
        [
            TitleActions.Share(new(card.Link, UriKind.Relative)),
            .. PersonLinks.Of(facts.Id, facts.ExternalIds, screen),
        ];

        return screen switch
        {
            Screen.Desktop =>
            [
                .. shared,
                TitleActions.More(TitleActions.Edit(PersonLinks.EditPage(facts.Id))),
            ],
            _ => shared,
        };
    }

    [Words(KnownForTitle)]
    public static NMCarousel? KnownForRow(this PersonTitles titles) =>
        CardRows.From(KnownForTitle, titles.KnownFor());

    // The page has the picture of the best known title that has one.
    private static string? BackdropOf(PersonTitles titles) =>
        titles.KnownFor().Select(card => card.Backdrop).FirstOrDefault(path => path is not null);
}
