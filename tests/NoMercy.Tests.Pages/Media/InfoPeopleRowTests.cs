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

using NoMercy.Database;
using NoMercy.Database.Models.People;
using NoMercy.Database.Queries.People;
using NoMercy.Kit.Own;
using NoMercy.NmSystem.Domain;
using NoMercy.Pages.Media.Cards;
using NoMercy.Pages.Media.Info;
using NoMercy.Rune;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>The people rows of the info page: the words of a card and the order of the cards.</summary>
[Trait("Category", "MediaPages")]
public sealed class InfoPeopleRowTests : IDisposable
{
    private const int FilmId = 801;
    private const int CrowdedFilmId = 802;
    private const int UnorderedFilmId = 803;
    private const int PicturedFilmId = 804;
    private const int SharedFilmId = 805;
    private const int ShowId = 901;
    private const int EpisodeId = 9010;
    private const int CastLimit = 150;
    private const int CrewLimit = 50;
    private const string MovieKind = MediaTypes.MovieMediaType;

    private static readonly string Film = FilmId.ToString();

    private readonly BudgetDatabase _database = new(movies: 0, shows: 0, extra: Seed);

    public void Dispose() => _database.Dispose();

    private static void Seed(MediaContext context)
    {
        BudgetDatabase.AddMovie(context, FilmId, "Film With People", BudgetDatabase.FilmsId);
        BudgetDatabase.AddMovie(context, CrowdedFilmId, "Crowded Film", BudgetDatabase.FilmsId);
        BudgetDatabase.AddMovie(context, UnorderedFilmId, "Unordered Film", BudgetDatabase.FilmsId);

        AddActor(context, 1, "No Photo Lead", null, "The Lead", 0);
        AddActor(context, 2, "Second Voice", "/2.jpg", "Robot (voice)", 2);
        AddActor(context, 3, "First Star", "/3.jpg", "Hero", 1);
        AddActor(context, 4, "Last Extra", "/4.jpg", "", 3).DeathDay = new(2020, 1, 1);

        AddMaker(context, 11, "Dee Director", "/11.jpg", "Director", 1);
        AddMaker(context, 12, "Wim Writer", "/12.jpg", "Writer", 2);
        AddMaker(context, 13, "Art Grip", "/13.jpg", "Grip", null);

        AddActor(context, 21, "Zed Lead", "/21.jpg", "Lead", null, UnorderedFilmId);
        AddActor(context, 22, "Abe Extra", "/22.jpg", "Extra", null, UnorderedFilmId);
        AddMaker(context, 23, "Zoe Chief", "/23.jpg", "Grip", null, UnorderedFilmId);
        AddMaker(context, 24, "Ann Helper", "/24.jpg", "Grip", null, UnorderedFilmId);

        BudgetDatabase.AddMovie(context, PicturedFilmId, "Pictured Film", BudgetDatabase.FilmsId);
        AddMaker(context, 31, "Amy First", "/z.jpg", "Grip", 1, PicturedFilmId);
        AddMaker(context, 32, "Bob Second", "/b.jpg", "Grip", 2, PicturedFilmId);

        BudgetDatabase.AddMovie(context, SharedFilmId, "Shared Film", BudgetDatabase.FilmsId);
        AddMaker(context, 41, "Nora Both", "/41.jpg", "Director", 1, SharedFilmId);
        AddCredit(context, 141, 41, "Writer", 2, movie: SharedFilmId);
        AddMaker(context, 42, "Ned Second", "/42.jpg", "Writer", 3, SharedFilmId);

        AddShowWithEpisodeDirector(context);

        for (int i = 0; i < CastLimit + 1; i++)
        {
            AddActor(context, 1000 + i, $"Actor {i:D3}", "/a.jpg", "Extra", i, CrowdedFilmId);
            AddMaker(context, 2000 + i, $"Maker {i:D3}", "/m.jpg", "Grip", i, CrowdedFilmId);
        }
    }

    private static Person AddActor(
        MediaContext context,
        int id,
        string name,
        string? profile,
        string character,
        int? order,
        int film = FilmId
    )
    {
        Person person = AddPerson(context, id, name, profile);
        Role role = new()
        {
            Id = id,
            Character = character,
            Order = order,
            CreditId = $"r{id}",
        };
        context.Add(role);
        context.Casts.Add(
            new()
            {
                Id = id,
                PersonId = id,
                MovieId = film,
                RoleId = role.Id,
                CreditId = role.CreditId,
            }
        );

        return person;
    }

    private static void AddMaker(
        MediaContext context,
        int id,
        string name,
        string? profile,
        string task,
        int? order,
        int film = FilmId
    )
    {
        AddPerson(context, id, name, profile);
        AddCredit(context, id, id, task, order, movie: film);
    }

    private static void AddCredit(
        MediaContext context,
        int id,
        int personId,
        string task,
        int? order,
        int? movie = null,
        int? episode = null,
        int? show = null
    )
    {
        Job job = new()
        {
            Id = id,
            Task = task,
            Order = order,
            CreditId = $"j{id}",
        };
        context.Add(job);
        context.Crews.Add(
            new()
            {
                Id = id,
                PersonId = personId,
                MovieId = movie,
                EpisodeId = episode,
                TvId = show,
                JobId = job.Id,
                CreditId = job.CreditId,
            }
        );
    }

    private static void AddShowWithEpisodeDirector(MediaContext context)
    {
        context.Tvs.Add(
            new()
            {
                Id = ShowId,
                Title = "Show With Crew",
                TitleSort = "show with crew",
                Overview = "A made-up show.",
                LibraryId = BudgetDatabase.FilmsId,
                NumberOfEpisodes = 1,
            }
        );
        context.LibraryTv.Add(new(BudgetDatabase.FilmsId, ShowId));
        context.Episodes.Add(
            new()
            {
                Id = EpisodeId,
                TvId = ShowId,
                SeasonNumber = 1,
                EpisodeNumber = 1,
                Title = "One",
            }
        );
        AddPerson(context, 51, "Eve Episode", "/51.jpg");
        AddCredit(context, 51, 51, "Director", null, episode: EpisodeId);
        // Stored before the job on the episode, with the same place.
        AddCredit(context, 50, 51, "Storyboard Artist", null, show: ShowId);

        AddPerson(context, 52, "Gus Guest", "/52.jpg");
        Role role = new()
        {
            Id = 52,
            Character = "Guest",
            Order = 1,
            CreditId = "r52",
        };
        context.Add(role);
        context.Casts.Add(
            new()
            {
                Id = 52,
                PersonId = 52,
                EpisodeId = EpisodeId,
                RoleId = role.Id,
                CreditId = role.CreditId,
            }
        );
    }

    [Fact]
    public async Task Cast_OfAShow_NamesTheGuestOfAnEpisode()
    {
        NMCarousel? row = await InfoPages.On(_database).Cast(MediaTypes.TvMediaType, $"{ShowId}");

        Assert.Equal(["Gus Guest"], Cards(row).Select(card => card.Title));
    }

    [Fact]
    public async Task Cast_OfAShow_HidesTheGuestFromAViewerWithoutASeatInItsLibrary()
    {
        InfoPageController page = InfoPages.On(_database, user: Guid.NewGuid());

        Assert.Empty(Cards(await page.Cast(MediaTypes.TvMediaType, $"{ShowId}")));
    }

    [Fact]
    public async Task ThePeopleList_LeavesOutAGuestOfOneEpisode()
    {
        List<PersonRow> people = await new PeopleQueries(_database.Viewing()).Listed(default);

        Assert.Contains(people, person => person.Name == "First Star");
        Assert.DoesNotContain(people, person => person.Name == "Gus Guest");
    }

    [Fact]
    public async Task Crew_OfAShow_TakesTheJobOnAnEpisodeBeforeTheOneOnTheShow()
    {
        NMCarousel? row = await InfoPages.On(_database).Crew(MediaTypes.TvMediaType, $"{ShowId}");

        Assert.Equal(
            [("Eve Episode", "Director")],
            Cards(row).Select(card => (card.Title, card.Subtitle?.Key))
        );
    }

    private static Person AddPerson(MediaContext context, int id, string name, string? profile)
    {
        Person person = new()
        {
            Id = id,
            Name = name,
            Profile = profile,
        };
        context.People.Add(person);

        return person;
    }

    private static List<NMCard> Cards(NMCarousel? row) =>
        [.. row!.Items.Select(item => Assert.IsType<NMCard>(item.Props))];

    [Fact]
    public async Task Cast_PutsThePeopleWithAPhotoFirst_ThenByRoleOrder()
    {
        List<NMCard> cards = Cards(await InfoPages.On(_database).Cast(MovieKind, Film));

        Assert.Equal(
            ["First Star", "Second Voice", "Last Extra †", "No Photo Lead"],
            cards.Select(card => card.Title)
        );
        Assert.Equal("Last Extra †", Assert.Single(cards, card => card.HasDied == true).Title);
    }

    [Fact]
    public async Task PeopleRows_WithoutAnOrder_KeepTheOrderOfTheCredits()
    {
        string film = UnorderedFilmId.ToString();

        List<NMCard> cast = Cards(await InfoPages.On(_database).Cast(MovieKind, film));
        List<NMCard> crew = Cards(await InfoPages.On(_database).Crew(MovieKind, film));

        Assert.Equal(["Zed Lead", "Abe Extra"], cast.Select(card => card.Title));
        Assert.Equal(["Zoe Chief", "Ann Helper"], crew.Select(card => card.Title));
    }

    [Fact]
    public async Task Cast_NamesTheCharacterWithoutTheVoiceMark()
    {
        List<NMCard> cards = Cards(await InfoPages.On(_database).Cast(MovieKind, Film));

        Assert.Equal(["Hero", "Robot", null, "The Lead"], cards.Select(card => card.Subtitle?.Key));
        Assert.False(cards[0].Subtitle?.Translate);
    }

    [Fact]
    public async Task Crew_NamesTheJob_AndPutsAJobWithoutAnOrderLast()
    {
        List<NMCard> cards = Cards(await InfoPages.On(_database).Crew(MovieKind, Film));

        Assert.Equal(
            [("Dee Director", "Director"), ("Wim Writer", "Writer"), ("Art Grip", "Grip")],
            cards.Select(card => (card.Title, card.Subtitle?.Key))
        );
    }

    [Theory]
    [InlineData(Screen.Desktop, "Bob Second", "Amy First")]
    [InlineData(Screen.Phone, "Amy First", "Bob Second")]
    public async Task Crew_GoesByPictureOnTheDesktopAndByOrderInTheApps(
        Screen screen,
        string first,
        string second
    )
    {
        string film = PicturedFilmId.ToString();

        List<NMCard> crew = Cards(await InfoPages.On(_database, screen).Crew(MovieKind, film));

        Assert.Equal([first, second], crew.Select(card => card.Title));
    }

    [Fact]
    public void CrewOfASet_OnTheDesktop_GoesByName()
    {
        List<PersonRow> crew =
        [
            new(1, "Zoe Chief", "/1.jpg", null),
            new(2, "Ann Helper", "/2.jpg", null),
        ];

        List<PersonRow> shown = crew.CrewOfSet(Screen.Desktop);

        Assert.Equal(["Ann Helper", "Zoe Chief"], shown.Select(person => person.Name));
    }

    [Fact]
    public async Task PeopleRows_StopAtTheirLimit()
    {
        string film = CrowdedFilmId.ToString();

        Assert.Equal(CastLimit, Cards(await InfoPages.On(_database).Cast(MovieKind, film)).Count);
        Assert.Equal(CrewLimit, Cards(await InfoPages.On(_database).Crew(MovieKind, film)).Count);
    }

    [Fact]
    public async Task WriterAndDirector_OnATv_HoldsTheWriterThenTheDirector()
    {
        NMCarousel? row = await InfoPages
            .On(_database, Screen.Tv)
            .WriterAndDirector(MovieKind, Film);

        Assert.Equal("info.writer_and_director", row!.Title!.Key);
        Assert.Equal(
            [("Wim Writer", "Writer"), ("Dee Director", "Director")],
            Cards(row).Select(card => (card.Title, card.Subtitle?.Key))
        );
    }

    [Fact]
    public async Task WriterAndDirector_OfAFilmByOnePerson_IsOneCard()
    {
        NMCarousel? row = await InfoPages
            .On(_database, Screen.Tv)
            .WriterAndDirector(MovieKind, $"{SharedFilmId}");

        Assert.Equal(["Nora Both"], Cards(row).Select(card => card.Title));
    }

    [Fact]
    public async Task WriterAndDirector_OfAShow_NamesTheDirectorOfAnEpisode()
    {
        NMCarousel? row = await InfoPages
            .On(_database, Screen.Tv)
            .WriterAndDirector(MediaTypes.TvMediaType, $"{ShowId}");

        Assert.Equal(["Eve Episode"], Cards(row).Select(card => card.Title));
    }
}
