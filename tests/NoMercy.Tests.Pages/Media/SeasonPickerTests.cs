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
using NoMercy.Database.Queries.TvShows;
using NoMercy.Kit.Own;
using NoMercy.NmSystem.Domain;
using NoMercy.Pages.Media.Cards;
using NoMercy.Pages.Texts;
using NoMercy.Rune;
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>The seasons of the show page: one row per season, and the season that is open.</summary>
[Trait("Category", "MediaPages")]
public sealed class SeasonPickerTests
{
    private const int ShowId = 2001;
    private const int RolloverPercent = 90;

    private static readonly ViewerTexts Dutch = new(new PageTexts(), "nl");

    private static readonly List<SeasonRow> SpecialsAndTwoSeasons =
    [
        new(0, "Specials"),
        new(1, "Season 1"),
        new(2, "Season 2"),
    ];

    private static readonly List<EpisodeRow> OnePerSeason =
    [
        Episode(season: 0, number: 1),
        Episode(season: 1, number: 1),
        Episode(season: 2, number: 1),
    ];

    private static readonly DateTime Now = new(2026, 12, 10, 20, 0, 0, DateTimeKind.Utc);

    private static EpisodeRow Episode(int season, int number, bool available = true) =>
        new()
        {
            Id = season * 100 + number,
            TvId = ShowId,
            SeasonNumber = season,
            EpisodeNumber = number,
            Title = $"Episode {number}",
            Available = available,
        };

    private static ContinueTarget NextUp(int season, int episode) =>
        new(
            Kind: MediaTypes.TvMediaType,
            Season: season,
            Episode: episode,
            Title: null,
            Progress: 0,
            MinutesLeft: null,
            Link: new("/tv/2001/watch", UriKind.Relative)
        );

    private static NMRowPicker? Picker(ShowSeasons show, Screen screen = Screen.Phone) =>
        SeasonPicker.From(show, screen, RolloverPercent, Now, Dutch);

    private static List<NMCarousel> Rows(NMRowPicker? picker) =>
        [.. picker?.Rows.Select(row => Assert.IsType<NMCarousel>(row.Props)) ?? []];

    private static List<NMEpisodeCard> Cards(NMCarousel row) =>
        [.. row.Items.Select(item => Assert.IsType<NMEpisodeCard>(item.Props))];

    private static List<string?> Titles(NMRowPicker? picker) =>
        [.. Rows(picker).Select(row => row.Title?.Key)];

    [Fact]
    public void Rows_AreTheSeasonsWithTheirNumberInFront() =>
        Assert.Equal(
            ["0 - Specials", "1 - Season 1", "2 - Season 2"],
            Titles(Picker(new(SpecialsAndTwoSeasons, OnePerSeason, null)))
        );

    [Fact]
    public void Season_WithoutAName_IsNamedByItsNumberInTheViewersLanguage()
    {
        Text? title = Assert.Single(Rows(Picker(new([new(3, null)], [], null)))).Title;

        Assert.Equal(SeasonPicker.UnnamedTitle, title?.Key);
        Assert.Equal("{ number = 3 }", $"{title?.Values}");
    }

    [Fact]
    public void OpenSeason_WithoutANextEpisode_IsSeasonOneAndNotTheSpecials() =>
        Assert.Equal(1, Picker(new(SpecialsAndTwoSeasons, OnePerSeason, null))?.Selected);

    [Fact]
    public void OpenSeason_WithoutSeasonOne_IsTheFirst() =>
        Assert.Equal(
            0,
            Picker(
                new(
                    [
                        new(2, "Season 2"),
                        new(3, "Season 3"),
                    ],
                    [],
                    null
                )
            )?.Selected
        );

    // A viewer who wants the latest season gets the newest one that has aired, never one that is only announced.
    [Theory]
    [InlineData(-1, 2)]
    [InlineData(1, 1)]
    public void LatestSeason_IsTheHighestThatHasAired(int daysUntilSeasonTwo, int expected)
    {
        EpisodeRow last = Episode(season: 2, number: 1, available: false) with
        {
            AirDate = Now.AddDays(daysUntilSeasonTwo),
        };
        List<EpisodeRow> episodes =
        [
            .. OnePerSeason.Take(2),
            last,
        ];

        Assert.Equal(expected, Picker(new(SpecialsAndTwoSeasons, episodes, null))?.Latest);
    }

    [Fact]
    public void LatestSeason_WithNothingAired_IsTheHighestAndNotTheSpecials() =>
        Assert.Equal(2, Picker(new(SpecialsAndTwoSeasons, [OnePerSeason[0]], null))?.Latest);

    [Fact]
    public void NextEpisode_OpensItsSeasonAndCarriesTheOnlyMark()
    {
        List<EpisodeRow> episodes =
        [
            .. OnePerSeason,
            Episode(season: 2, number: 2),
        ];

        NMRowPicker? picker = Picker(
            new(SpecialsAndTwoSeasons, episodes, NextUp(season: 2, episode: 2))
        );

        Assert.Equal(2, picker?.Selected);
        NMEpisodeCard marked = Assert.Single(Rows(picker).SelectMany(Cards), card =>
            card.Mark is not null
        );
        Assert.Equal((2, 2), (marked.Season, marked.Episode));
        Assert.Equal(SeasonPicker.NextTitle, marked.Mark?.Key);
    }

    [Fact]
    public void EpisodeWithoutAFile_IsUnavailableAndOpensNothing()
    {
        List<EpisodeRow> episodes = [Episode(season: 1, number: 1, available: false)];

        NMRowPicker? picker = Picker(new([new(1, "Season 1")], episodes, null));

        NMEpisodeCard card = Assert.Single(Rows(picker).SelectMany(Cards));
        Assert.True(card.Unavailable);
        Assert.Null(card.Link);
    }

    [Fact]
    public void SeasonWithoutEpisodes_HoldsOneCardThatSaysSo()
    {
        NMRowPicker? picker = Picker(new([new(1, "Season 1")], [], null));

        NMEpisodeCard card = Assert.Single(Rows(picker).SelectMany(Cards));
        Assert.Equal("Nog niet bekend", card.Name);
        Assert.True(card.Unavailable);
        Assert.Null(card.Link);
    }

    // Without a picture and a color of the show it was an empty dark box.
    [Fact]
    public void SeasonWithoutEpisodes_ShowsTheBackdropOfTheShowAndItsAirDate()
    {
        SeasonRow announced = new(4, "Season 4")
        {
            AirDate = new(2027, 4, 1, 0, 0, 0, DateTimeKind.Utc),
            Backdrop = "/show.jpg",
            ColorPalette = """{"backdrop":{"dominant":"rgb(10,20,30)"}}""",
        };

        NMEpisodeCard card = Assert.Single(
            Rows(Picker(new([announced], [], null), Screen.Desktop)).SelectMany(Cards)
        );

        Assert.Equal("/show.jpg", card.Still);
        Assert.Equal("2027-04-01", card.AirDate);
        Assert.Equal("rgb(10,20,30)", card.ColorPalette?.Still?.Dominant);
    }

    [Theory]
    [InlineData(Screen.Phone)]
    [InlineData(Screen.Tablet)]
    public void SeasonWithoutEpisodes_OnAHandheld_HasNoPictureAndNoDate(Screen screen)
    {
        SeasonRow announced = new(4, "Season 4")
        {
            AirDate = new(2027, 4, 1, 0, 0, 0, DateTimeKind.Utc),
            Backdrop = "/show.jpg",
        };

        NMEpisodeCard card = Assert.Single(
            Rows(Picker(new([announced], [], null), screen)).SelectMany(Cards)
        );

        Assert.Null(card.Still);
        Assert.Null(card.AirDate);
    }

    [Fact]
    public void Tv_ListsOnlyWhatPlays()
    {
        List<EpisodeRow> episodes =
        [
            Episode(season: 1, number: 1, available: false),
            Episode(season: 2, number: 1),
            Episode(season: 2, number: 2, available: false),
        ];

        NMRowPicker? picker = Picker(new(SpecialsAndTwoSeasons, episodes, null), Screen.Tv);

        Assert.Equal(["2 - Season 2"], Titles(picker));
        Assert.Equal(1, Assert.Single(Rows(picker).SelectMany(Cards)).Episode);
    }

    [Fact]
    public void Tv_ListsEveryEpisodeOfAShowThatIsNotHeld()
    {
        List<EpisodeRow> episodes = [Episode(season: 1, number: 1, available: false)];
        ShowSeasons show = new([new(1, "Season 1")], episodes, NextUp: null, IsHeld: false);

        NMEpisodeCard card = Assert.Single(Rows(Picker(show, Screen.Tv)).SelectMany(Cards));

        Assert.True(card.Unavailable);
    }

    [Fact]
    public void ShowWithoutSeasons_HasNoPicker() => Assert.Null(Picker(new([], [], null)));
}
