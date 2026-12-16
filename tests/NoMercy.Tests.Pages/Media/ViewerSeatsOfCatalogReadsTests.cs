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
using NoMercy.Database.Models.Common;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.Playlists;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Queries.Anime;
using NoMercy.Database.Queries.Genres;
using NoMercy.Database.Queries.Libraries;
using NoMercy.Database.Queries.Overview;
using NoMercy.Database.Queries.Paging;
using NoMercy.Database.Queries.Playlists;
using NoMercy.Database.Queries.Titles;
using NoMercy.Database.Viewers;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>
/// The anime, genre, library, overview and list-item reads open the viewer's context: a viewer
/// without a seat sees nothing, even when the id passed in belongs to a user who has one.
/// </summary>
[Trait("Category", "MediaPages")]
public sealed class ViewerSeatsOfCatalogReadsTests : IDisposable
{
    private const int FilmId = 7001;
    private const int ThemeId = 7301;
    private const int GenreId = 28;
    private const int CollectionId = 7201;

    private static readonly Guid Stranger = Guid.Parse("00000000-0000-4000-8000-000000000042");
    private static readonly Guid Caller = BudgetDatabase.Caller;
    private static readonly Guid ListId = Guid.Parse("00000000-0000-4000-8000-000000000777");
    private static readonly DateOnly Today = new(2026, 1, 1);
    private static readonly Ulid SpecialId = Ulid.Parse("01JSEATSPEC1A1000000000000");

    private readonly BudgetDatabase _database = new(movies: 0, shows: 0, extra: Seed);

    public void Dispose() => _database.Dispose();

    private static void Seed(MediaContext context)
    {
        BudgetDatabase.AddMovie(context, FilmId, "Seat Film", BudgetDatabase.FilmsId);
        context.AnimeThemes.Add(new AnimeTheme { Id = ThemeId, Name = "seat theme" });
        context.AnimeThemeMovie.Add(
            new AnimeThemeMovie { AnimeThemeId = ThemeId, MovieId = FilmId }
        );
        context.Genres.Add(new Genre { Id = GenreId, Name = "Action" });
        context.GenreMovie.Add(new GenreMovie { GenreId = GenreId, MovieId = FilmId });
        context.Collections.Add(
            new Collection
            {
                Id = CollectionId,
                Title = "Seat Collection",
                TitleSort = "seat collection",
                LibraryId = BudgetDatabase.FilmsId,
                Library = null!,
            }
        );
        context.CollectionMovie.Add(new CollectionMovie(CollectionId, FilmId));
        context.Specials.Add(new Special { Id = SpecialId, Title = "Seat Special" });
        context.SpecialItems.Add(new SpecialItem { SpecialId = SpecialId, MovieId = FilmId });
        context.SpecialUser.Add(new SpecialUser { SpecialId = SpecialId, UserId = Caller });
        context.MovieUser.Add(new MovieUser(FilmId, Caller));
        context.UserPlaylists.Add(
            new UserPlaylist
            {
                Id = ListId,
                Name = "Seat list",
                UserId = Caller,
            }
        );
        context.PlaylistItems.Add(
            new PlaylistItem
            {
                UserPlaylistId = ListId,
                Kind = PlaylistItemKind.Movie,
                MovieId = FilmId,
            }
        );
    }

    private ViewerContexts Member => _database.Viewing();

    private ViewerContexts Outsider => _database.Viewing(Stranger);

    [Fact]
    public async Task AnimeRows_ViewerWithoutTheLibrary_ListsNoTheme() =>
        (await new AnimeGroupQueries(Outsider).Listed(Caller, AnimeGroupKind.Theme, "en", default))
            .Should()
            .BeEmpty();

    [Fact]
    public async Task AnimeRows_ViewerWithTheLibrary_ListsTheTheme() =>
        (
            await new AnimeGroupQueries(Member).Rows(
                Caller,
                AnimeGroupKind.Theme,
                AnimeCarouselOrder.MostTitles,
                Today,
                10,
                "en",
                default
            )
        )
            .Select(row => row.Id)
            .Should()
            .Equal(ThemeId);

    [Fact]
    public async Task Genres_ViewerWithoutTheLibrary_ListsNoGenre() =>
        (await new GenreQueries(Outsider).Listed(Caller, "en", default)).Should().BeEmpty();

    [Fact]
    public async Task Genres_ViewerWithTheLibrary_ListsTheGenre() =>
        (await new GenreQueries(Member).Listed(Caller, "en", default))
            .Select(row => row.Id)
            .Should()
            .Equal(GenreId);

    [Fact]
    public async Task LibraryTitles_ViewerWithoutTheLibrary_ListsNothing() =>
        (
            await new LibraryQueries(Outsider).Titles(
                Caller,
                BudgetDatabase.FilmsId,
                50,
                TitleCursor.Start,
                default
            )
        )
            .Should()
            .BeEmpty();

    [Fact]
    public async Task LibraryNewest_ViewerWithoutTheLibrary_ListsNothing() =>
        (
            await new LibraryQueries(Outsider).NewestInLibrary(
                Caller,
                BudgetDatabase.FilmsId,
                "en",
                10,
                default
            )
        )
            .Should()
            .BeEmpty();

    [Fact]
    public async Task LibraryTitles_ViewerWithTheLibrary_ListsTheFilm() =>
        (
            await new LibraryQueries(Member).Titles(
                Caller,
                BudgetDatabase.FilmsId,
                50,
                TitleCursor.Start,
                default
            )
        )
            .Select(card => card.Id)
            .Should()
            .Equal(FilmId);

    [Fact]
    public async Task Libraries_ViewerWithoutTheSeat_ListsNoLibraryEvenForAMemberId() =>
        (await new LibraryQueries(Outsider).Libraries(Caller, default)).Should().BeEmpty();

    [Fact]
    public async Task LibraryMenu_ViewerWithoutTheSeat_ListsNoLibraryEvenForAMemberId() =>
        (await new LibraryQueries(Outsider).Menu(Caller, default)).Should().BeEmpty();

    [Fact]
    public async Task Libraries_ViewerWithTheSeat_ListsTheLibrary() =>
        (await new LibraryQueries(Member).Libraries(Caller, default))
            .Select(library => library.Id)
            .Should()
            .Contain(BudgetDatabase.FilmsId);

    [Fact]
    public async Task SpecialCard_ViewerWithoutTheLibraryOfItsItems_FindsNoSpecial() =>
        (await new OverviewQueries(Outsider).SpecialCard(SpecialId, default)).Should().BeNull();

    [Fact]
    public async Task SpecialCard_ViewerWithTheLibraryOfItsItems_FindsTheSpecial() =>
        (await new OverviewQueries(Member).SpecialCard(SpecialId, default)).Should().NotBeNull();

    [Fact]
    public async Task Overview_ViewerWithoutTheLibrary_PicksFavoritesAndCollectionsOfNothing()
    {
        OverviewQueries queries = new(Outsider);

        (await queries.RandomTitles(Caller, "en", default)).Should().BeEmpty();
        (await queries.Collections(Caller, "en", 10, default)).Should().BeEmpty();
        (await queries.Favorites(Caller, "en", default)).Should().BeEmpty();
    }

    [Fact]
    public async Task Overview_ViewerWithTheLibrary_PicksTheFilmAndTheCollection()
    {
        OverviewQueries queries = new(Member);

        (await queries.RandomTitles(Caller, "en", default))
            .Select(card => card.Id)
            .Should()
            .Equal(FilmId);
        (await queries.Collections(Caller, "en", 10, default))
            .Select(card => card.Id)
            .Should()
            .Equal(CollectionId.ToString());
    }

    [Fact]
    public async Task PlaylistItems_ViewerWithoutTheLibrary_ListsNothing() =>
        (await new PlaylistItemQueries(Outsider).Titles(Caller, ListId, "en", default))
            .Should()
            .BeEmpty();

    [Fact]
    public async Task PlaylistItems_ViewerWithTheLibrary_ListsTheFilm() =>
        (await new PlaylistItemQueries(Member).Titles(Caller, ListId, "en", default))
            .Select(card => card.Id)
            .Should()
            .Equal(FilmId);
}
