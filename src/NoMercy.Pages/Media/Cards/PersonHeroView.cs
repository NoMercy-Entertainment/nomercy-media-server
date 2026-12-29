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
using NoMercy.Pages.Drawers;
using NoMercy.Pages.Texts;
using NoMercy.Rune;

namespace NoMercy.Pages.Media.Cards;

public static class PersonHeroView
{
    public const string KnownForTitle = "person.known_for";
    public const string BiographyTitle = "library.base.biography";

    public const string ReadMoreTitle = "library.base.read_more";
    public const string BiographyName = "biography";

    private const string DeathMark = " †";
    private const string ReadIcon = "bookOpen";

    /// <summary>The buttons under the big picture of a TV page; none for a person with no biography.</summary>
    public static NMInfoHero? ToTvButtons(this PersonTitles titles, string panelId) =>
        string.IsNullOrWhiteSpace(titles.Person.Facts.Biography) switch
        {
            true => null,
            false => new NMInfoHero().WithControls(
                DrawerActions.Open(panelId).WithTitle(ReadMoreTitle).WithIcon(ReadIcon)
            ),
        };

    /// <summary>The whole biography in a side panel, as the data holds it.</summary>
    public static NMDrawer? ToBiographyPanel(this PersonTitles titles) =>
        titles.Person.Facts.Biography switch
        {
            { } text when !string.IsNullOrWhiteSpace(text) => new NMDrawer()
                .WithId(BiographyName)
                .WithTitle(BiographyTitle)
                .WithClose(DrawerActions.CloseIcon())
                .WithBodyText(NoMercy.Rune.Words.Verbatim(text))
                .WithHasOverlay()
                .WithPosition(DrawerPosition.Right)
                .WithSize(DrawerSize.Lg),
            _ => null,
        };

    /// <summary>The name, biography and best known picture of the person as a TV page draws them.</summary>
    public static NMHero ToBigPicture(this PersonTitles titles)
    {
        PageCard card = PageCard.From(titles.Person.Facts);
        string mark = titles.Person.Facts.DeathDay switch
        {
            null => string.Empty,
            _ => DeathMark,
        };

        PageCard? known = BestKnown(titles);
        // The page is about the person: the hero stays, and it does not follow the title in focus.
        NMHero hero = KitCards
            .Hero(
                HeroCard.From(card with { Title = card.Title + mark, Backdrop = known?.Backdrop })
            )
            .WithIsFixed()
            .WithPortrait(titles.Person.Facts.Profile ?? string.Empty);

        return KitPalette.Of(known?.ColorPalette?.Backdrop) switch
        {
            null => hero,
            { } colors => hero.WithColorPalette(new() { Backdrop = colors }),
        };
    }

    // A desktop names the biography; on a phone and a tablet the text stands alone, as in today's app.
    [Words(BiographyTitle)]
    private static NMOverview BiographyOf(PersonFacts facts, Screen screen)
    {
        NMOverview biography = NMOverview.From(facts.Biography);

        return screen switch
        {
            Screen.Desktop => NMOverview
                .From(SentencePerLine(facts.Biography))
                .WithTitle(BiographyTitle),
            _ => biography,
        };
    }

    private static readonly string[] SentenceEnds = [". ", ".\n"];
    private static readonly string[] SourceCredits = ["Wikipedia", "CC-"];

    // Today's desktop page starts each sentence on its own line and leaves out the credit of the source.
    private static string? SentencePerLine(string? biography) =>
        biography switch
        {
            null => null,
            _ => string.Join(
                ".\n",
                biography
                    .Split(SentenceEnds, StringSplitOptions.None)
                    .Where(sentence =>
                        !SourceCredits.Any(credit =>
                            sentence.Contains(credit, StringComparison.Ordinal)
                        )
                    )
            ),
        };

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

    // No heart: the server has no like route for a person. Today the app shares and the desktop page has a menu.
    private static IEnumerable<UiAction> ControlsOf(PersonFacts facts, PageCard card, Screen screen)
    {
        IEnumerable<UiAction> links = PersonLinks.Of(facts.Id, facts.ExternalIds, screen);

        return screen switch
        {
            Screen.Desktop =>
            [
                .. links,
                TitleActions.More(TitleActions.Edit(PersonLinks.EditPage(facts.Id))),
            ],
            _ => [TitleActions.Share(new(card.Link, UriKind.Relative)), .. links],
        };
    }

    [Words(KnownForTitle)]
    public static NMCarousel? KnownForRow(this PersonTitles titles) =>
        CardRows.From(KnownForTitle, titles.KnownFor());

    // The page has the picture of the best known title that has one.
    private static string? BackdropOf(PersonTitles titles) => BestKnown(titles)?.Backdrop;

    private static PageCard? BestKnown(PersonTitles titles) =>
        titles.KnownFor().FirstOrDefault(card => card.Backdrop is not null);
}
