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
using NoMercy.Pages.Drawers;
using NoMercy.Pages.Media.Cards;
using NoMercy.Pages.Media.Info;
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

    private const string OtherSite = """{"twitter_id":"example"}""";

    private static PersonTitles Titles(
        DateTime? died = null,
        string? externalIds = null,
        string biography = "Made up."
    )
    {
        PersonFacts facts = new(
            Id: 7,
            Name: "Example Person",
            Biography: biography,
            BirthDay: new DateTime(1967, 3, 30),
            DeathDay: died,
            PlaceOfBirth: "Example City",
            Profile: "/one.jpg",
            KnownForDepartment: "Acting",
            ColorPalette: null,
            ExternalIdsJson: externalIds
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

    private static NMContainer Work(Screen screen) =>
        Assert.IsType<NMContainer>(Titles().ToInfoHero(screen, Dutch).Extra?.Props);

    private static List<NMCreditList> Lists(Screen screen) =>
        [.. PartsIn(Work(screen)).OfType<NMCreditList>()];

    // The parts of a container and of the containers in it, in their order on the page.
    private static IEnumerable<object> PartsIn(NMContainer container) =>
        container
            .Items.Select(item => item.Props)
            .SelectMany<object, object>(part =>
                part switch
                {
                    NMContainer inner => PartsIn(inner),
                    _ => [part],
                }
            );

    private static List<NMDetails> Facts(Screen screen) =>
        [.. Titles().ToInfoHero(screen, Dutch).Info.Select(part => part.Props).OfType<NMDetails>()];

    private static List<UiAction> Buttons(Screen screen, string? externalIds = null) =>
        [.. Titles(externalIds: externalIds).ToInfoHero(screen, Dutch).Actions ?? []];

    [Theory]
    [InlineData(Screen.Desktop, new[] { "/tv/2", "/movie/1", "/movie/1" })]
    [InlineData(Screen.Tablet, new[] { "/tv/2" })]
    [InlineData(Screen.Phone, new[] { "/tv/2" })]
    public void Work_InTheHandIsOnlyWhatTheServerHolds(Screen screen, string[] links)
    {
        Assert.Equal(
            links,
            Lists(screen).SelectMany(list => list.Items ?? []).Select(item => item.Link)
        );
    }

    [Theory]
    [InlineData(Screen.Desktop, true)]
    [InlineData(Screen.Tablet, false)]
    [InlineData(Screen.Phone, false)]
    public void Buttons_HaveNoHeart_TheMenuOnADesktopAndShareInTheHand(Screen screen, bool hasMenu)
    {
        List<string> ids = [.. Buttons(screen).Select(action => action.Id)];

        Assert.DoesNotContain("like", ids);
        Assert.Equal((hasMenu, !hasMenu), (ids.Contains("manage"), ids.Contains("share")));
    }

    [Theory]
    [InlineData(Screen.Desktop, "Made up.\nBorn in a story.")]
    [InlineData(Screen.Phone, "Made up. From Wikipedia. Born in a story.")]
    public void Biography_OnADesktopHasASentencePerLineWithoutItsSource(Screen screen, string text)
    {
        PersonTitles titles = Titles(biography: "Made up. From Wikipedia. Born in a story.");

        NMOverview biography = Assert.Single(
            titles.ToInfoHero(screen, Dutch).Info.Select(part => part.Props).OfType<NMOverview>()
        );
        Assert.Equal(text, biography.Text);
    }

    [Theory]
    [InlineData(Screen.Desktop, new[] { "link-tmdb" })]
    [InlineData(Screen.Phone, new string[0])]
    public void Links_InTheHandNeedASiteThatKnowsThePerson(Screen screen, string[] links)
    {
        Assert.Equal(
            links,
            Buttons(screen)
                .Select(action => action.Id)
                .Where(id => id.StartsWith("link-", StringComparison.Ordinal))
        );
    }

    [Theory]
    [InlineData(Screen.Desktop, "TMDB")]
    [InlineData(Screen.Phone, "The Movie Database")]
    public void CatalogLink_IsNamedAsToday(Screen screen, string name)
    {
        UiAction link = Buttons(screen, OtherSite).Single(action => action.Id == "link-tmdb");

        Assert.Equal(Words.Verbatim(name), link.Title);
    }

    [Fact]
    public void Facts_StandInTheOrderOfTodaysScreen()
    {
        static IEnumerable<string> Ids(NMDetails row) => (row.Items ?? []).Select(item => item.Id);

        Assert.Equal(
            ["known-for", "credits", "gender", "birthday", "place-of-birth"],
            Ids(Assert.Single(Facts(Screen.Desktop)))
        );
        Assert.Equal(
            ["known-for,credits,birthday", "gender,place-of-birth"],
            Facts(Screen.Phone).Select(row => string.Join(',', Ids(row)))
        );
    }

    [Theory]
    [InlineData(Screen.Desktop, "person.known_credits")]
    [InlineData(Screen.Tablet, "person.credits")]
    [InlineData(Screen.Phone, "person.credits")]
    public void Credits_AreNamedAsToday(Screen screen, string title)
    {
        DetailItem credits = (Facts(screen)[0].Items ?? []).Single(item => item.Id == "credits");

        Assert.Equal((title, "3"), (credits.Label.Key, credits.Value));
    }

    [Fact]
    public void Work_HasNoLineUnderTheCardsInTheHand()
    {
        Assert.All(PartsIn(Work(Screen.Phone)), part =>
            Assert.True(part is NMCarousel or NMCreditList)
        );
    }

    [Fact]
    public void Work_InTheHandKeepsRoomBesideTheListsAndNoneBesideTheCards()
    {
        object[] parts = [.. Work(Screen.Phone).Items.Select(item => item.Props)];

        Assert.IsType<NMCarousel>(parts[0]);
        Assert.Equal(18, Assert.IsType<NMContainer>(parts[1]).Properties?.HorizontalPadding);
    }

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
        NMDetails details = Assert.Single(Facts(Screen.Desktop));

        Assert.Equal("Vrouw", details.Items?.Single(item => item.Id == "gender").Value);
    }

    [Fact]
    public void Work_IsOneListPerGroupThatHasAny()
    {
        Assert.Equal(
            [CreditGroup.ActingTitle, CreditGroup.ProductionTitle, CreditGroup.CrewTitle],
            Lists(Screen.Desktop).Select(list => list.Title?.Key)
        );
    }

    [Fact]
    public void Credit_OfAHeldTitle_NamesTheRolesAndCanBePlayed()
    {
        CreditListItem credit = Assert.Single(Lists(Screen.Desktop)[0].Items ?? []);

        Assert.Equal(["Hero", "Singer"], credit.Roles);
        Assert.Equal((2020, 4), (credit.Year, credit.Episodes));
        Assert.Equal(("/tv/2", "/tv/2/watch"), (credit.Link, credit.Play));
    }

    [Fact]
    public void Credit_OfATitleElsewhere_LinksWithoutPlay()
    {
        CreditListItem credit = Assert.Single(Lists(Screen.Desktop)[1].Items ?? []);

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

    [Fact]
    public void TvButtons_OpenThePanelWithTheWholeBiography()
    {
        string panel = DrawerActions.IdOf<PersonPageController>("WholeBiography", "biography", "7");
        NMInfoHero buttons = Assert.IsType<NMInfoHero>(Titles().ToTvButtons(panel));
        UiAction read = Assert.Single(buttons.Actions!);

        Assert.Equal("/pages/person/7/WholeBiography#biography", panel);
        Assert.Equal(DrawerActions.OpenKind, read.Action.Kind);
        Assert.Equal(panel, read.Action.Target);

        NMDrawer drawer = Assert.IsType<NMDrawer>(Titles().ToBiographyPanel());

        Assert.Equal("biography", drawer.Id);
        Assert.Equal(NoMercy.Rune.Words.Verbatim("Made up."), drawer.BodyText);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void TvButtons_AreNotThereWithoutABiography(string biography)
    {
        PersonTitles titles = Titles(biography: biography);

        Assert.Null(titles.ToTvButtons("panel"));
        Assert.Null(titles.ToBiographyPanel());
    }

    [Fact]
    public void BigPicture_ShowsThePortraitOfThePerson()
    {
        Assert.Equal("/one.jpg", Titles().ToBigPicture().Portrait);
    }
}
