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

using FluentAssertions;
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.People;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Models.Users;
using NoMercy.Database.Queries.Continue;
using NoMercy.Database.Queries.People;
using NoMercy.Database.Queries.Titles;
using NoMercy.Database.Queries.TvShows;
using NoMercy.NmSystem.Domain;
using NoMercy.Pages.Media.Cards;
using NoMercy.Pages.Media.Info;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;
using Screen = NoMercy.Rune.Screen;

namespace NoMercy.Tests.Pages.Media;

/// <summary>The viewer reaches a title only through a library it holds a seat in, for every page provider method.</summary>
[Trait("Category", "MediaPages")]
public sealed class ViewerAccessTests : IDisposable
{
    private const int FilmId = 7001;
    private const int OtherFilmId = 7002;
    private const int HiddenFilmId = 7003;
    private const int ShowId = 2001;
    private const int UnheldShowId = 9100125;
    private const int PersonId = 7101;

    private static readonly Guid Stranger = Guid.Parse("00000000-0000-4000-8000-000000000042");

    private readonly BudgetDatabase _database = new(extra: Seed);

    public void Dispose() => _database.Dispose();

    private static void Seed(MediaContext context)
    {
        BudgetDatabase.AddMovie(context, FilmId, "Seat Film", BudgetDatabase.FilmsId);
        BudgetDatabase.AddMovie(context, OtherFilmId, "Related Film", BudgetDatabase.FilmsId);
        context.People.Add(new Person { Id = PersonId, Name = "Made Up Person" });
        context.Casts.Add(
            new Cast
            {
                Id = 71010,
                PersonId = PersonId,
                MovieId = FilmId,
            }
        );
        context.Crews.Add(
            new Crew
            {
                Id = 71011,
                PersonId = PersonId,
                MovieId = FilmId,
            }
        );
        context.Recommendations.Add(
            new Recommendation
            {
                MediaId = OtherFilmId,
                MovieFromId = FilmId,
                Title = "Related",
            }
        );
        context.Recommendations.Add(
            new Recommendation
            {
                MediaId = UnheldShowId,
                TvFromId = ShowId,
                Title = "Related Show",
                Poster = "/related-show.jpg",
            }
        );
        context.WatchListItems.Add(
            new WatchListItem { UserId = BudgetDatabase.Caller, MovieId = FilmId }
        );
        context.MovieUser.Add(new(FilmId, BudgetDatabase.Caller));
        BudgetDatabase.AddMovie(context, HiddenFilmId, "Hidden Film", BudgetDatabase.DecoyId);
        AddPlay(context, FilmId);
        AddPlay(context, HiddenFilmId);
        context.Seasons.Add(
            new Season
            {
                Id = 70200,
                TvId = ShowId,
                SeasonNumber = 1,
                Title = "One",
            }
        );
    }

    private static void AddPlay(MediaContext context, int movieId) =>
        context.UserData.Add(
            new()
            {
                MovieId = movieId,
                VideoFileId = context.VideoFiles.Local.First(row => row.MovieId == movieId).Id,
                UserId = BudgetDatabase.Caller,
                Time = 60,
                LastPlayedDate = "2026-12-01T10:00:00Z",
                Type = MediaTypes.MovieMediaType,
            }
        );

    private InfoPageProvider Provider(Guid user) =>
        new(
            new TitleInfoQueries(_database.Viewing(user)),
            new TitleQueries(_database.Viewing(user)),
            new TitleHeadQueries(_database.Viewing(user)),
            new SeasonEpisodeQueries(_database.Viewing(user)),
            NoTmdb.Titles(_database.Viewing(user).Viewer)
        );

    private InfoPageProvider Member => Provider(BudgetDatabase.Caller);

    private InfoPageProvider Outsider => Provider(Stranger);

    [Fact]
    public async Task Title_ViewerWithoutTheLibrary_ReturnsNull() =>
        (await Outsider.Title(MediaTypes.MovieMediaType, FilmId, default)).Should().BeNull();

    [Fact]
    public async Task Title_ViewerWithTheLibrary_ReturnsTheTitle() =>
        (await Member.Title(MediaTypes.MovieMediaType, FilmId, default))!.Id.Should().Be(FilmId);

    [Fact]
    public async Task Facts_ViewerWithoutTheLibrary_ReturnsNull() =>
        (await Outsider.Facts(MediaTypes.MovieMediaType, FilmId, default)).Should().BeNull();

    [Fact]
    public async Task Facts_ViewerWithTheLibrary_ReturnsTheFacts() =>
        (await Member.Facts(MediaTypes.MovieMediaType, FilmId, default)).Should().NotBeNull();

    [Fact]
    public async Task IsLiked_ViewerWithoutTheLibrary_ReturnsFalse() =>
        (await Outsider.IsLiked(MediaTypes.MovieMediaType, FilmId, default)).Should().BeFalse();

    [Fact]
    public async Task IsLiked_ViewerWithTheLibraryWhoLikesIt_ReturnsTrue() =>
        (await Member.IsLiked(MediaTypes.MovieMediaType, FilmId, default)).Should().BeTrue();

    [Fact]
    public async Task OnWatchList_ViewerWithoutTheLibrary_ReturnsFalse() =>
        (await Outsider.OnWatchList(MediaTypes.MovieMediaType, FilmId, default)).Should().BeFalse();

    [Fact]
    public async Task OnWatchList_ViewerWithTheLibrary_ReturnsTrue() =>
        (await Member.OnWatchList(MediaTypes.MovieMediaType, FilmId, default)).Should().BeTrue();

    [Fact]
    public async Task Cast_ViewerWithoutTheLibrary_ReturnsNobody() =>
        (await Outsider.Cast(MediaTypes.MovieMediaType, FilmId, default)).Should().BeEmpty();

    [Fact]
    public async Task Cast_ViewerWithTheLibrary_ReturnsThePerson() =>
        (await Member.Cast(MediaTypes.MovieMediaType, FilmId, default))
            .Select(person => person.Id)
            .Should()
            .Equal(PersonId);

    [Fact]
    public async Task Crew_ViewerWithoutTheLibrary_ReturnsNobody() =>
        (await Outsider.Crew(MediaTypes.MovieMediaType, FilmId, default)).Should().BeEmpty();

    [Fact]
    public async Task Crew_ViewerWithTheLibrary_ReturnsThePerson() =>
        (await Member.Crew(MediaTypes.MovieMediaType, FilmId, default))
            .Select(person => person.Id)
            .Should()
            .Equal(PersonId);

    [Fact]
    public async Task Seasons_ViewerWithoutTheLibrary_ReturnsNothing()
    {
        ShowSeasons show = await Outsider.Seasons(ShowId, Screen.Phone, default);

        show.Seasons.Should().BeEmpty();
        show.Episodes.Should().BeEmpty();
        show.NextUp.Should().BeNull();
    }

    [Fact]
    public async Task Seasons_ViewerWithTheLibrary_ReturnsTheSeasonItsEpisodesAndTheNextOne()
    {
        ShowSeasons show = await Member.Seasons(ShowId, Screen.Phone, default);

        show.Seasons.Select(season => season.SeasonNumber).Should().Equal(1);
        show.Episodes.Should().HaveCount(2);
        show.NextUp?.Episode.Should().Be(1);
    }

    [Fact]
    public async Task Seasons_OnTheDesktop_LeavesTheNextEpisodeOut() =>
        (await Member.Seasons(ShowId, Screen.Desktop, default)).NextUp.Should().BeNull();

    [Fact]
    public async Task Related_ViewerWithoutTheLibrary_ReturnsNone() =>
        (
            await Outsider.Related(
                RelatedKind.Recommendations,
                MediaTypes.MovieMediaType,
                FilmId,
                default
            )
        )
            .Should()
            .BeEmpty();

    [Fact]
    public async Task Related_ViewerWithTheLibrary_ReturnsTheRelatedTitle() =>
        (
            await Member.Related(
                RelatedKind.Recommendations,
                MediaTypes.MovieMediaType,
                FilmId,
                default
            )
        )
            .Select(card => card.Id)
            .Should()
            .Equal(OtherFilmId);

    [Fact]
    public async Task Related_OfAShow_IsOnlyForAViewerOfThatShow()
    {
        (await RelatedShows(Member)).Should().Equal(UnheldShowId);
        (await RelatedShows(Outsider)).Should().BeEmpty();
    }

    private static async Task<IEnumerable<int>> RelatedShows(InfoPageProvider viewer) =>
        (
            await viewer.Related(
                RelatedKind.Recommendations,
                MediaTypes.TvMediaType,
                ShowId,
                default
            )
        ).Select(card => card.Id);

    [Fact]
    public async Task Hero_ViewerWithoutTheLibrary_ReturnsNull() =>
        (
            await new TitleInfoQueries(_database.Viewing(Stranger)).Hero(
                MediaTypes.MovieMediaType,
                FilmId,
                default
            )
        )
            .Should()
            .BeNull();

    [Fact]
    public async Task Hero_ViewerWithTheLibrary_ReturnsTheTitleAndItsLikeAndWatchList()
    {
        InfoHeroRow? hero = await new TitleInfoQueries(_database.Viewing()).Hero(
            MediaTypes.MovieMediaType,
            FilmId,
            default
        );

        hero!.Title.Id.Should().Be(FilmId);
        hero.OnWatchList.Should().BeTrue();
        hero.Facts.Favorite.Should().BeTrue();
    }

    [Fact]
    public async Task Continue_PlayInALibraryTheViewerLacks_IsLeftOut()
    {
        List<ContinueRow> rows = await new ContinueQueries(_database.Viewing()).ForViewer(default);

        rows.Select(row => row.TitleId).Should().Equal(FilmId);
    }

    [Fact]
    public async Task Title_NobodySignedIn_ReturnsNull() =>
        (await Provider(Guid.Empty).Title(MediaTypes.MovieMediaType, FilmId, default))
            .Should()
            .BeNull();

    [Fact]
    public void Jobs_PlainContext_SeeEveryTitleOfEveryLibrary()
    {
        using MediaContext context = _database.CreateDbContext();

        context.Movies.Select(movie => movie.Id).Should().Contain([FilmId, OtherFilmId, 9000]);
    }
}
