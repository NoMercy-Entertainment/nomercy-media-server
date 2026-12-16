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

/// <summary>The hero of an info page: each part is built from one piece of the row.</summary>
public static class InfoHeroView
{
    public const string ExternalLinksTitle = "External links";
    public const string CreditLine = "Data provided by The Movie Database (TMDB).";

    // The order of the info page: each tag list in turn, then the links and the credit.
    private static readonly TagKind[] TagOrder =
    [
        TagKind.Genre,
        TagKind.Writer,
        TagKind.Creator,
        TagKind.Director,
        TagKind.Keyword,
        TagKind.Network,
        TagKind.Company,
        TagKind.Provider,
    ];

    // A creator and a network belong to a show; a movie has no slot for them.
    private static readonly TagKind[] ShowOnly = [TagKind.Creator, TagKind.Network];

    public static NMInfoHero ToInfoHero(this InfoHeroRow hero, string kind, bool canManage)
    {
        PageCard card = PageCard.From(hero.Title);
        Uri link = new(card.Link, UriKind.Relative);
        int id = hero.Title.Id;

        return new NMInfoHero()
            .WithBackdrop(NMBackdrop.From(hero.Backdrop ?? card.Backdrop))
            .WithLogo(NMLogo.From(card.Logo))
            .WithPoster(KitCards.Card(PosterOf(card)))
            .WithTitle(NMTitle.From(card.Title))
            .WithControls(
                TitleActions.Play(link, hero.Available, hero.NextUp),
                TitleActions.Trailer(hero.Facts.Videos),
                TitleActions.Share(link),
                TitleActions.Like(link, hero.Liked),
                TitleActions.WatchList(link, hero.OnWatchList),
                TitleActions.AddToList(kind, id, hero.Lists),
                canManage switch
                {
                    true => TitleActions.Manage(kind, id, link),
                    false => null,
                }
            )
            .WithInfo(InfoItems(card, hero.Facts, kind));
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
        string kind
    ) =>
        [
            NMFacts.From(HeroFactsOf(card, facts, kind)),
            NMOverview.From(card.Overview),
            .. TagOrder
                .Where(tagKind => kind == MediaTypes.TvMediaType || !ShowOnly.Contains(tagKind))
                .Select(tagKind => NMTags.From(facts.ToTagList(tagKind))),
            NMTags.From(ExternalLinksTitle, ExternalLinks(facts, kind, card.Id)),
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
        List<Tag> links = [new(1, "TheMovieDb", null, $"https://themoviedb.org/{kind}/{id}")];

        if (!string.IsNullOrEmpty(facts.ImdbId))
            links.Add(new(2, "IMDb", null, $"https://imdb.com/title/{facts.ImdbId}"));

        if (!string.IsNullOrEmpty(facts.TvdbId))
            links.Add(
                new(
                    3,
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
            TagKind.Provider => facts.Providers.Select(provider => new Tag(
                provider.ProviderId,
                provider.Name,
                provider.Logo,
                provider.Link
            )),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };

    private static Tag Plain(HeadTag tag) => new(tag.Id, tag.Name, tag.Image);

    // The info page lists a person by name, as a link to the person; the photo is on the cast and crew rows.
    private static Tag Person(HeadTag person) =>
        new(person.Id, person.Name, null, $"/person/{person.Id}");
}
