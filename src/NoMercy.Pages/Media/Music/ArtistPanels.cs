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

using NoMercy.Database.Queries.Music;
using NoMercy.Kit;
using NoMercy.Kit.Own;
using NoMercy.Rune;

namespace NoMercy.Pages.Media.Music;

/// <summary>The tabs under the banner of an artist on a desktop: each has the cover beside its own content.</summary>
public static class ArtistPanels
{
    public const string HomeTitle = "nav.home";
    public const string AlbumsTitle = "nav.albums";
    public const string FeaturedTitle = "music.featured";
    public const string PlaylistsTitle = "music.playlists";
    public const string AboutTitle = "music.about";
    public const string MostPlayedTitle = "music.your_most_played";
    public const string AllSongsTitle = "music.all_songs";
    public const string GuestsTitle = "music.featured_artists";

    private const int PanelPadding = 32;
    private const int BlockSpacing = 32;
    private const int CoverSpacing = 16;
    private const int ExcerptLength = 200;

    /// <summary>The tabs of an artist; a tab with nothing in it is left out.</summary>
    public static NMTabPanels Of(ArtistFacts facts) =>
        new NMTabPanels()
            .WithId("artist")
            .WithItems([
                Panel("home", HomeTitle, Side(facts), Songs(facts)),
                CardsPanel("albums", AlbumsTitle, facts, facts.Albums),
                CardsPanel("featured", FeaturedTitle, facts, facts.Featured),
                CardsPanel("playlists", PlaylistsTitle, facts, facts.LikedAlbums),
                Panel("about", AboutTitle, Cover(facts.Head), About(facts)),
            ]);

    private static NMContainer Panel(string id, Text title, IComponent side, NMContainer content) =>
        new NMContainer()
            .WithId(id)
            .WithTitle(title)
            .WithLayout(ContainerLayout.Aside)
            .WithProperties(
                new()
                {
                    HorizontalPadding = PanelPadding,
                    VerticalPadding = PanelPadding,
                    Spacing = PanelPadding,
                }
            )
            .WithItems([side, content]);

    private static NMContainer? CardsPanel(
        string id,
        Text title,
        ArtistFacts facts,
        IReadOnlyList<MusicCardRow> cards
    ) =>
        cards.Count switch
        {
            0 => null,
            _ => Panel(
                id,
                title,
                Side(facts),
                Column(
                    0,
                    new NMGrid()
                        .WithId($"{id}-cards")
                        .WithItems(cards.Select(MusicStartPageController.Card))
                )
            ),
        };

    private static NMContainer Column(int spacing, params IComponent?[] items) =>
        new NMContainer()
            .WithLayout(ContainerLayout.Column)
            .WithProperties(
                new()
                {
                    HorizontalPadding = 0,
                    VerticalPadding = 0,
                    Spacing = spacing,
                }
            )
            .WithItems(items);

    private static NMContainer Songs(ArtistFacts facts) =>
        Column(
            BlockSpacing,
            Tracks("most-played", MostPlayedTitle, facts, line => line.Favorite),
            Tracks("songs", AllSongsTitle, facts, _ => true)
        );

    private static NMTrackList? Tracks(
        string id,
        Text title,
        ArtistFacts facts,
        Func<MusicTrackLine, bool> isShown
    )
    {
        List<MusicTrackLine> lines = [.. facts.Lines.Where(isShown)];

        return lines.Count switch
        {
            0 => null,
            _ => new NMTrackList()
                .WithId(id)
                .WithTitle(title)
                .WithColumns([MusicTrackList.AlbumColumn])
                .WithItems(lines.Select(line => MusicTrackRows.Row(line, facts.List))),
        };
    }

    private static NMContainer Side(ArtistFacts facts) =>
        Column(
            BlockSpacing,
            Column(CoverSpacing, Cover(facts.Head), Paragraph(Excerpt(facts.Head.Description))),
            Genres(facts),
            Guests(facts.Guests)
        );

    private static NMContainer About(ArtistFacts facts) =>
        Column(
            BlockSpacing,
            Paragraph(facts.Head.Description),
            Genres(facts),
            Guests(facts.Guests)
        );

    private static NMImage Cover(MusicHeadRow head)
    {
        NMImage cover = new NMImage()
            .WithAlt(NoMercy.Rune.Words.Verbatim(head.Name))
            .WithAspectRatio("square");

        return MusicStartPageController.Served(head.Cover) switch
        {
            null => cover,
            { } source => cover.WithSrc(source),
        };
    }

    private static NMOverview? Paragraph(string? text) =>
        string.IsNullOrWhiteSpace(text) switch
        {
            true => null,
            false => NMOverview.From(text),
        };

    // The whole sentences that fit under the cover; the About tab holds the full text.
    private static string? Excerpt(string? text)
    {
        if (text is null || text.Length <= ExcerptLength)
            return text;

        return text[..(text.LastIndexOf('.', ExcerptLength - 1) + 1)];
    }

    private static NMTags? Genres(ArtistFacts facts) =>
        TagsOf(facts.Genres, "genres")?.WithLayout(TagsLayout.Pills);

    private static NMTags? Guests(IReadOnlyList<MusicRef> guests) =>
        TagsOf(guests, "artists")?.WithLayout(TagsLayout.Faces).WithHeader(GuestsTitle);

    private static NMTags? TagsOf(IReadOnlyList<MusicRef> refs, string pages) =>
        refs.Count switch
        {
            0 => null,
            _ => new NMTags().WithItems([
                .. refs.Select(one => new Tag(
                    one.Id,
                    one.Name,
                    MusicStartPageController.Served(one.Cover),
                    $"/music/{pages}/{one.Id}"
                )),
            ]),
        };
}
