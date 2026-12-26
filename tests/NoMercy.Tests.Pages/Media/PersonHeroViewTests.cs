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

using NoMercy.Database.Models.People;
using NoMercy.Database.Queries.People;
using NoMercy.Kit;
using NoMercy.Kit.Own;
using NoMercy.NmSystem.Domain;
using NoMercy.Pages.Media.Cards;
using NoMercy.Pages.Texts;
using NoMercy.Rune;
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>What a person page says about the work of the person, held by the server or not.</summary>
[Trait("Category", "MediaPages")]
public class PersonHeroViewTests
{
    private static readonly ViewerTexts Dutch = new(new PageTexts(), "nl");

    private static readonly PersonCredit Voice = new()
    {
        CreditId = "voice",
        Kind = MediaTypes.TvMediaType,
        TitleId = 2,
        Title = "Held Show",
        IsActing = true,
        Role = "Hero (voice) / Singer",
        Released = new DateTime(2020, 1, 2),
        Episodes = 4,
        Fame = 1,
    };

    private static readonly PersonCredit Producer = new()
    {
        CreditId = "producer",
        Kind = MediaTypes.MovieMediaType,
        TitleId = 1,
        Title = "Film Elsewhere",
        IsActing = false,
        Role = "Executive Producer",
        Backdrop = "/elsewhere.jpg",
        Fame = 9,
    };

    private static readonly PersonCredit Editor = Producer with
    {
        CreditId = "editor",
        Role = "Editor",
    };

    private static PersonTitles Titles(DateTime? died = null)
    {
        PersonFacts facts = new(
            Id: 7,
            Name: "Example Person",
            Biography: "Made up.",
            BirthDay: new DateTime(1967, 3, 30),
            DeathDay: died,
            PlaceOfBirth: "Example City",
            Profile: "/one.jpg",
            KnownForDepartment: "Acting",
            ColorPalette: null,
            ExternalIdsJson: null
        );
        PageCard held = new()
        {
            Kind = Voice.Kind,
            Id = $"{Voice.TitleId}",
            Title = Voice.Title,
            Link = "/tv/2",
        };

        return new(
            new(facts, IsAdult: false, TmdbGender.Female, ["/one.jpg"], [Voice, Producer, Editor]),
            new Dictionary<string, PageCard> { [held.Shows] = held }
        );
    }

    private static List<NMCreditList> Lists(NMInfoHero hero) =>
        [
            .. Assert
                .IsType<NMContainer>(hero.Extra?.Props)
                .Items.Select(item => item.Props)
                .OfType<NMCreditList>(),
        ];

    [Theory]
    [InlineData(Screen.Desktop, PersonHeroView.BiographyTitle)]
    [InlineData(Screen.Phone, null)]
    public void Biography_HasItsNameAboveItOnADesktopOnly(Screen screen, string? title)
    {
        NMOverview biography = Assert.Single(
            Titles().ToInfoHero(screen, Dutch).Info.Select(part => part.Props).OfType<NMOverview>()
        );

        Assert.Equal("Made up.", biography.Text);
        Assert.Equal(title, biography.Title?.Key);
    }

    [Fact]
    public void Gender_IsInTheViewersLanguage()
    {
        NMDetails details = Assert.Single(
            Titles()
                .ToInfoHero(Screen.Desktop, Dutch)
                .Info.Select(part => part.Props)
                .OfType<NMDetails>()
        );

        Assert.Equal("Vrouw", details.Items?.Single(item => item.Id == "gender").Value);
    }

    [Fact]
    public void Work_IsOneListPerGroupThatHasAny()
    {
        Assert.Equal(
            [CreditGroup.ActingTitle, CreditGroup.ProductionTitle, CreditGroup.CrewTitle],
            Lists(Titles().ToInfoHero(Screen.Desktop, Dutch)).Select(list => list.Title?.Key)
        );
    }

    [Fact]
    public void Credit_OfAHeldTitle_NamesTheRolesAndCanBePlayed()
    {
        CreditListItem credit = Assert.Single(
            Lists(Titles().ToInfoHero(Screen.Desktop, Dutch))[0].Items ?? []
        );

        Assert.Equal(["Hero", "Singer"], credit.Roles);
        Assert.Equal((2020, 4), (credit.Year, credit.Episodes));
        Assert.Equal(("/tv/2", "/tv/2/watch"), (credit.Link, credit.Play));
    }

    [Fact]
    public void Credit_OfATitleElsewhere_LinksWithoutPlay()
    {
        CreditListItem credit = Assert.Single(
            Lists(Titles().ToInfoHero(Screen.Desktop, Dutch))[1].Items ?? []
        );

        Assert.Equal("/movie/1", credit.Link);
        Assert.Null(credit.Play);
        Assert.Null(credit.Year);
    }

    [Fact]
    public void KnownFor_HoldsEachTitleOnce_TheBestKnownFirst()
    {
        Assert.Equal(["/movie/1", "/tv/2"], Titles().KnownFor().Select(card => card.Link));
    }

    [Fact]
    public void HeldIn_LeavesOutWhatTheServerHasNot()
    {
        PersonTitles titles = Titles();

        Assert.Equal(["/tv/2"], titles.HeldIn(CreditGroup.Acting()).Select(card => card.Link));
        Assert.Empty(titles.HeldIn(CreditGroup.Production()));
    }

    [Fact]
    public void BigPicture_MarksAPersonWhoDied()
    {
        NMHero hero = Titles(died: new DateTime(2020, 3, 29)).ToBigPicture();

        Assert.Equal("Example Person †", hero.Title);
        Assert.Equal("Example Person", Titles().ToBigPicture().Title);
    }
}
