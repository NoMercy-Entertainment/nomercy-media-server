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

using System.Globalization;
using NoMercy.Database.Queries.Titles;
using NoMercy.Kit.Own;
using NoMercy.NmSystem.Domain;
using NoMercy.Rune;

namespace NoMercy.Pages.Media.Cards;

/// <summary>The hero of an info page: each part is built from one piece of the row.</summary>
public static class InfoHeroView
{
    public const string ExternalLinksTitle = "External links";
    public const string CreditLine = "Data provided by The Movie Database (TMDB).";

    // The lists of the phone app; a TV shows none.
    private static readonly TagKind[] TouchTags =
    [
        TagKind.Genre,
        TagKind.Writer,
        TagKind.Director,
        TagKind.Keyword,
    ];

    // The order of the desktop page: each tag list in turn, then the links and the credit.
    private static readonly TagKind[] DesktopTags =
    [
        TagKind.Genre,
        TagKind.Writer,
        TagKind.Creator,
        TagKind.Director,
        TagKind.Keyword,
        TagKind.Network,
        TagKind.Company,
    ];

    // A creator and a network belong to a show; a movie has no slot for them.
    private static readonly TagKind[] ShowOnly = [TagKind.Creator, TagKind.Network];

    /// <summary>The picture, logo and overview of the title as a TV page draws them.</summary>
    public static NMHero ToBigPicture(this InfoHeroRow hero)
    {
        PageCard card = PageCard.From(hero.Title);

        return KitCards.Hero(
            HeroCard.From(card with { Backdrop = hero.Backdrop ?? card.Backdrop })
        );
    }

    public static NMInfoHero ToInfoHero(this InfoHeroRow hero, string kind, HeroViewer viewer)
    {
        PageCard card = PageCard.From(hero.Title);
        Uri link = new(card.Link, UriKind.Relative);

        return viewer.Screen switch
        {
            Screen.Tv => TvButtons(hero, link, kind),
            _ => FullHero(hero, card, link, kind, viewer),
        };
    }

    // A TV button shows its words, so the watch list one names what a press does now.
    private static NMInfoHero TvButtons(InfoHeroRow hero, Uri link, string kind)
    {
        UiAction watchList = TitleActions.WatchList(link, hero.OnWatchList);

        return new NMInfoHero().WithControls(
            PlayFor(Screen.Tv, hero, link),
            TitleActions
                .Trailer(kind, hero.Title.Id, hero.Facts.Videos)
                .WithIcon(TitleActions.TvTrailerIcon),
            hero.OnWatchList switch
            {
                true => watchList.WithTitle(TitleActions.RemoveWatchListTitle),
                false => watchList,
            }
        );
    }

    private static NMInfoHero FullHero(
        InfoHeroRow hero,
        PageCard card,
        Uri link,
        string kind,
        HeroViewer viewer
    )
    {
        int id = hero.Title.Id;

        return new NMInfoHero()
            .WithBackdrop(NMBackdrop.From(hero.Backdrop ?? card.Backdrop))
            .WithLogo(NMLogo.From(card.Logo))
            .WithPoster(KitCards.Card(PosterOf(card)))
            .WithTitle(NMTitle.From(card.Title))
            .WithControls([
                PlayFor(viewer.Screen, hero, link),
                TitleActions.Trailer(kind, id, hero.Facts.Videos),
                SeenFor(viewer, hero, kind),
                TitleActions.Share(link),
                TitleActions.Like(link, hero.Liked),
                .. ListButtons(hero, link, kind, viewer),
            ])
            .WithInfo(InfoItems(card, hero.Facts, kind, viewer.Screen));
    }

    // The desktop row stays short: the lists stand in its menu, before what only a manager does.
    private static UiAction[] ListButtons(
        InfoHeroRow hero,
        Uri link,
        string kind,
        HeroViewer viewer
    )
    {
        UiAction addToList = TitleActions.AddToList(kind, hero.Title.Id, hero.Lists);
        UiAction[] managerItems = viewer.CanManage switch
        {
            true => ManagerItems(hero, link, kind, viewer),
            false => [],
        };

        return (viewer.Screen, managerItems) switch
        {
            (Screen.Desktop, _) =>
            [
                TitleActions.More([
                    TitleActions.WatchListItem(link, hero.OnWatchList),
                    addToList,
                    .. managerItems,
                ]),
            ],
            (_, []) =>
            [
                TitleActions.WatchList(link, hero.OnWatchList),
                addToList,
            ],
            _ =>
            [
                TitleActions.WatchList(link, hero.OnWatchList),
                addToList,
                TitleActions.Manage(managerItems),
            ],
        };
    }

    // Only the desktop menu adds to a library and lists the missing episodes, as today.
    private static UiAction[] ManagerItems(
        InfoHeroRow hero,
        Uri link,
        string kind,
        HeroViewer viewer
    )
    {
        UiAction? missing = (kind, viewer.ManagesOnDesktop) switch
        {
            (MediaTypes.TvMediaType, true) => TitleActions.MissingEpisodes(link),
            _ => null,
        };
        UiAction?[] items =
        [
            .. TitleActions.ReloadItems(link),
            TitleActions.AddToLibrary(link, viewer.Libraries),
            missing,
            .. TitleActions.RecordItems(kind, hero.Title.Id, link),
        ];

        return [.. items.OfType<UiAction>()];
    }

    // Only the desktop page has a watched button.
    private static UiAction? SeenFor(HeroViewer viewer, InfoHeroRow hero, string kind) =>
        viewer switch
        {
            { Screen: Screen.Desktop, CanWriteHistory: true } => TitleActions.Seen(
                kind,
                hero.Title.Id,
                hero.Watched
            ),
            _ => null,
        };

    // Only the desktop page names the services that have a title the server cannot play.
    private static UiAction PlayFor(Screen screen, InfoHeroRow hero, Uri link)
    {
        UiAction play = TitleActions.Play(link, hero.Available, hero.NextUp);

        return (screen, hero.Available) switch
        {
            (Screen.Desktop, false) => TitleActions.WatchOptions(hero.Facts.Providers) ?? play,
            (_, false) => TitleActions.Unavailable(link),
            _ => play,
        };
    }

    // The poster of the page is the picture alone: no have-of-total count (the facts carry it) and no name strip (the title is beside it).
    private static PageCard PosterOf(PageCard card) =>
        card with
        {
            HaveItems = null,
            NumberOfItems = null,
            Title = string.Empty,
        };

    private static IEnumerable<IComponent?> InfoItems(
        PageCard card,
        TitleHeadFacts facts,
        string kind,
        Screen screen
    ) =>
        [
            NMFacts.From(HeroFactsOf(card, facts, kind)),
            NMOverview.From(card.Overview),
            .. TagsOn(screen)
                .Where(tagKind => kind == MediaTypes.TvMediaType || !ShowOnly.Contains(tagKind))
                .Select(tagKind => NMTags.From(facts.ToTagList(tagKind))),
            .. screen switch
            {
                Screen.Desktop => Sources(facts, kind, card.Id),
                _ => [],
            },
        ];

    private static TagKind[] TagsOn(Screen screen) =>
        screen switch
        {
            Screen.Desktop => DesktopTags,
            Screen.Phone or Screen.Tablet => TouchTags,
            _ => [],
        };

    private static IComponent?[] Sources(TitleHeadFacts facts, string kind, string id) =>
        [
            NMTags.From(ExternalLinksTitle, ExternalLinks(facts, kind, id)),
            NMCredit.From(CreditLine),
        ];

    // A show counts its episodes with a file against all of them; a movie has one item and shows no count.
    private static HeroFacts HeroFactsOf(PageCard card, TitleHeadFacts facts, string kind) =>
        kind switch
        {
            MediaTypes.TvMediaType => facts.ToHeroFacts() with
            {
                Have = card.HaveItems,
                Total = card.NumberOfItems,
            },
            _ => facts.ToHeroFacts(),
        };

    // TMDB always; IMDb and TVDB when the title has that id.
    private static List<Tag> ExternalLinks(TitleHeadFacts facts, string kind, string id)
    {
        List<Tag> links = [new("1", "TheMovieDb", null, $"https://themoviedb.org/{kind}/{id}")];

        if (!string.IsNullOrEmpty(facts.ImdbId))
            links.Add(new("2", "IMDb", null, $"https://imdb.com/title/{facts.ImdbId}"));

        if (!string.IsNullOrEmpty(facts.TvdbId))
            links.Add(
                new(
                    "3",
                    "TheTvDb",
                    null,
                    $"https://thetvdb.com/?tab=series&id={facts.TvdbId}&lid=eng"
                )
            );

        return links;
    }

    public static HeroFacts ToHeroFacts(this TitleHeadFacts facts) =>
        new(
            facts.Year,
            facts.DurationSeconds,
            facts.VoteAverage,
            facts.Certification,
            facts.EpisodeCount
        );

    public static TagList ToTagList(this TitleHeadFacts facts, TagKind kind) =>
        new(kind, [.. TagsOf(facts, kind)]);

    private static IEnumerable<Tag> TagsOf(TitleHeadFacts facts, TagKind kind) =>
        kind switch
        {
            TagKind.Genre => facts.Genres.Select(Plain),
            TagKind.Keyword => facts.Keywords.Select(Plain),
            TagKind.Company => facts.Companies.Select(Plain),
            TagKind.Network => facts.Networks.Select(Plain),
            TagKind.Creator => facts.Creators.Select(Person),
            TagKind.Writer => facts.Writers.Select(Person),
            TagKind.Director => facts.Directors.Select(Person),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };

    private static string IdOf(HeadTag tag) => tag.Id.ToString(CultureInfo.InvariantCulture);

    private static Tag Plain(HeadTag tag) => new(IdOf(tag), tag.Name, tag.Image);

    // The info page lists a person by name, as a link to the person; the photo is on the cast and crew rows.
    private static Tag Person(HeadTag person) =>
        new(IdOf(person), person.Name, null, $"/person/{person.Id}");
}
