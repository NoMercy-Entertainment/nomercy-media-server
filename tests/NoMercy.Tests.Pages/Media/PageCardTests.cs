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

using NoMercy.Database.Queries.Continue;
using NoMercy.Database.Queries.Overview;
using NoMercy.Database.Queries.Titles;
using NoMercy.Pages.Media.Cards;
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>Each query row becomes a card with its own link, its own title and the art and counts of the row.</summary>
[Trait("Category", "MediaPages")]
public class PageCardTests
{
    private static readonly DateTime AddedOn = new(2026, 3, 4, 5, 6, 7, DateTimeKind.Utc);

    private static TitleCardRow TitleRow(string kind, string title) =>
        new()
        {
            Kind = kind,
            Id = 42,
            Title = title,
            TitleSort = "sort-key",
            Poster = "/poster.jpg",
            Backdrop = "/backdrop.jpg",
            Logo = "/logo.png",
            Overview = "A short overview.",
            ColorPalette = null,
            HaveItems = 3,
            NumberOfItems = 8,
            Added = AddedOn,
        };

    [Fact]
    public void A_title_row_card_links_to_its_title_and_keeps_its_sort_key_and_added_date()
    {
        PageCard card = PageCard.From(TitleRow("tv", "Some Show"));

        card.Kind.Should().Be("tv");
        card.Id.Should().Be("42");
        card.Title.Should().Be("Some Show");
        card.TitleSort.Should().Be("sort-key");
        card.Link.Should().Be("/tv/42");
        card.Overview.Should().Be("A short overview.");
        card.Poster.Should().Be("/poster.jpg");
        card.Backdrop.Should().Be("/backdrop.jpg");
        card.Logo.Should().Be("/logo.png");
        card.HaveItems.Should().Be(3);
        card.NumberOfItems.Should().Be(8);
        card.Added.Should().Be(AddedOn);
    }

    [Fact]
    public void An_overview_card_of_a_collection_drops_the_collection_suffix()
    {
        OverviewCardRow row = new()
        {
            Kind = "collection",
            TitleId = 7,
            Title = "Heroes Collection",
            TitleSort = "heroes collection",
            Poster = "/poster.jpg",
            Backdrop = "/backdrop.jpg",
            Logo = "/logo.png",
            Overview = "A short overview.",
            HaveItems = 2,
            NumberOfItems = 5,
        };

        PageCard card = PageCard.From(row);

        card.Title.Should().Be("Heroes");
        card.Link.Should().Be("/collection/7");
        card.Id.Should().Be("7");
        card.Poster.Should().Be("/poster.jpg");
        card.Backdrop.Should().Be("/backdrop.jpg");
        card.Logo.Should().Be("/logo.png");
        card.Overview.Should().Be("A short overview.");
        card.HaveItems.Should().Be(2);
        card.NumberOfItems.Should().Be(5);
        card.TitleSort.Should().Be("heroes collection");
        card.Added.Should().BeNull();
    }

    [Theory]
    [InlineData(1, KitCards.OneItem)]
    [InlineData(0, KitCards.GroupItems)]
    [InlineData(7, KitCards.GroupItems)]
    public void An_overview_card_of_a_list_says_in_words_how_much_it_holds(int held, string words)
    {
        PageCard card = PageCard.From(
            new OverviewCardRow
            {
                Kind = OverviewCardRow.PlaylistKind,
                ListId = Guid.NewGuid(),
                Title = "My Collection",
                HaveItems = held,
                NumberOfItems = held,
            }
        );

        (card.Subtitle?.Key).Should().Be(words);
        card.Subtitle?.Values.Should().BeEquivalentTo(new { count = held });
        card.HaveItems.Should().BeNull();
        card.NumberOfItems.Should().BeNull();
    }

    [Fact]
    public void An_overview_card_of_a_list_opens_on_the_lists_page()
    {
        Guid listId = Guid.NewGuid();
        OverviewCardRow row = new()
        {
            Kind = OverviewCardRow.PlaylistKind,
            ListId = listId,
            Title = "My Collection",
            HaveItems = 1,
            NumberOfItems = 1,
        };

        PageCard card = PageCard.From(row);

        card.Link.Should().Be($"/lists/{listId}");
        card.Title.Should().Be("My Collection");
    }

    [Fact]
    public void A_continue_card_opens_the_player_of_its_title()
    {
        ContinueRow row = new()
        {
            Kind = "movie",
            TitleId = 11,
            Title = "Some Movie",
            Poster = "/poster.jpg",
            Backdrop = "/backdrop.jpg",
            Logo = "/logo.png",
            Overview = "A short overview.",
            HaveItems = 1,
            NumberOfItems = 1,
        };

        PageCard card = PageCard.From(row);

        card.Kind.Should().Be("movie");
        card.Id.Should().Be("11");
        card.Title.Should().Be("Some Movie");
        card.Link.Should().Be("/movie/11/watch");
        card.Poster.Should().Be("/poster.jpg");
        card.Backdrop.Should().Be("/backdrop.jpg");
        card.Logo.Should().Be("/logo.png");
        card.Overview.Should().Be("A short overview.");
        card.HaveItems.Should().Be(1);
        card.NumberOfItems.Should().Be(1);
    }

    [Fact]
    public void A_continue_card_of_a_show_names_the_episode_it_starts_on()
    {
        ContinueRow row = new()
        {
            Kind = "tv",
            TitleId = 12,
            Title = "Some Show",
            HaveItems = 10,
            NumberOfItems = 12,
            StartsOn = new(2, 5),
        };

        PageCard.From(row).Link.Should().Be("/tv/12/watch?season=2&episode=5");
    }
}
