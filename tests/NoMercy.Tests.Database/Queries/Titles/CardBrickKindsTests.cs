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
using Microsoft.EntityFrameworkCore;
using NoMercy.Database;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.Users;
using NoMercy.Database.Queries.Continue;
using NoMercy.Database.Queries.Movies;
using NoMercy.Database.Queries.Shared;
using NoMercy.Database.Queries.Titles;
using NoMercy.Database.Queries.TvShows;
using NoMercy.NmSystem.Domain;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Database.Queries.Titles;

/// <summary>A movie, a show and a collection get the same card fields from the title list and from continue watching.</summary>
[Trait("Category", "Unit")]
public sealed class CardBrickKindsTests : IDisposable
{
    private const int FilmId = 5101;
    private const int EmptyFilmId = 5102;
    private const int ShowId = 6101;
    private const int CollectionId = 7101;

    private readonly BudgetDatabase _database = new(movies: 0, shows: 0, extra: Seed);

    public void Dispose() => _database.Dispose();

    private static void Seed(MediaContext context)
    {
        BudgetDatabase.AddMovie(context, FilmId, "Made Up Film", BudgetDatabase.FilmsId);
        context.Movies.Add(
            new()
            {
                Id = EmptyFilmId,
                Title = "Made Up Empty Film",
                TitleSort = "made up empty film",
                LibraryId = BudgetDatabase.FilmsId,
            }
        );
        context.Images.Add(Logo(930, "en", 8.5, "/film-logo.png"));
        context.Tvs.Add(
            new()
            {
                Id = ShowId,
                Title = "Made Up Show",
                TitleSort = "made up show",
                Overview = "About the made up show.",
                Poster = "/show-poster.jpg",
                LibraryId = BudgetDatabase.FilmsId,
                NumberOfEpisodes = 5,
            }
        );
        context.Episodes.Add(
            new()
            {
                Id = 61010,
                TvId = ShowId,
                SeasonNumber = 1,
                EpisodeNumber = 1,
                Title = "One",
            }
        );
        context.VideoFiles.Add(
            new()
            {
                Id = Ulid.NewUlid(),
                EpisodeId = 61010,
                Folder = "/s",
                HostFolder = "/s",
                Filename = "e.mkv",
                Languages = "en",
                Quality = "1080p",
                Share = "s",
            }
        );
        context.Collections.Add(
            new()
            {
                Id = CollectionId,
                Title = "Made Up Collection",
                Overview = "About the made up collection.",
                Poster = "/collection-poster.jpg",
                Backdrop = "/collection-backdrop.jpg",
                LibraryId = BudgetDatabase.FilmsId,
            }
        );
        context.CollectionMovie.AddRange(
            new CollectionMovie(CollectionId, FilmId),
            new CollectionMovie(CollectionId, EmptyFilmId)
        );
        context.UserData.AddRange(
            Seen("2026-12-01T10:00:00.0000000Z", movie: FilmId),
            Seen("2026-12-02T10:00:00.0000000Z", show: ShowId),
            Seen("2026-12-03T10:00:00.0000000Z", collection: CollectionId)
        );
    }

    private static Image Logo(int id, string language, double vote, string path) =>
        new()
        {
            Id = id,
            MovieId = FilmId,
            Type = "logo",
            Iso6391 = language,
            VoteAverage = vote,
            FilePath = path,
        };

    private static UserData Seen(
        string lastPlayed,
        int? movie = null,
        int? show = null,
        int? collection = null
    ) =>
        new()
        {
            UserId = BudgetDatabase.Caller,
            MovieId = movie,
            TvId = show,
            CollectionId = collection,
            VideoFileId = Ulid.NewUlid(),
            Type = "video",
            Time = 60,
            LastPlayedDate = lastPlayed,
        };

    private async Task<ContinueRow> ContinueRowOf(string kind)
    {
        List<ContinueRow> rows = await new ContinueQueries(_database).ForUser(
            BudgetDatabase.Caller,
            default
        );
        return rows.Single(row => row.Kind == kind);
    }

    private static Shown Face(CardFace card) =>
        new()
        {
            Title = card.Title,
            Poster = card.Poster,
            Backdrop = card.Backdrop,
            Logo = card.Logo,
            Overview = card.Overview,
            ColorPalette = card.ColorPalette,
            HaveItems = card.HaveItems,
            NumberOfItems = card.NumberOfItems,
        };

    private sealed record Shown
    {
        public required string Title { get; init; }
        public string? Poster { get; init; }
        public string? Backdrop { get; init; }
        public string? Logo { get; init; }
        public string? Overview { get; init; }
        public string? ColorPalette { get; init; }
        public required int HaveItems { get; init; }
        public required int NumberOfItems { get; init; }
    }

    [Fact]
    public async Task Continue_Movie_KeepsTheFieldsItAlwaysHad()
    {
        ContinueRow row = await ContinueRowOf(MediaTypes.MovieMediaType);

        Face(row)
            .Should()
            .Be(
                new Shown
                {
                    Title = "Made Up Film",
                    Poster = $"/p-{FilmId}.jpg",
                    Backdrop = $"/backdrop-{FilmId}.jpg",
                    Logo = "/film-logo.png",
                    Overview = "About Made Up Film.",
                    ColorPalette = "",
                    HaveItems = 1,
                    NumberOfItems = 1,
                }
            );
        row.Id.Should().Be(FilmId.ToString());
        row.LastPlayed.Should().Be("2026-12-01T10:00:00.0000000Z");
    }

    [Fact]
    public async Task Continue_Show_KeepsTheFieldsItAlwaysHad()
    {
        ContinueRow row = await ContinueRowOf(MediaTypes.TvMediaType);

        Face(row)
            .Should()
            .Be(
                new Shown
                {
                    Title = "Made Up Show",
                    Poster = "/show-poster.jpg",
                    Backdrop = null,
                    Logo = null,
                    Overview = "About the made up show.",
                    ColorPalette = "",
                    HaveItems = 1,
                    NumberOfItems = 5,
                }
            );
        row.Id.Should().Be(ShowId.ToString());
        row.LastPlayed.Should().Be("2026-12-02T10:00:00.0000000Z");
    }

    [Fact]
    public async Task Continue_Collection_KeepsTheFieldsItAlwaysHad()
    {
        ContinueRow row = await ContinueRowOf(MediaTypes.CollectionMediaType);

        Face(row)
            .Should()
            .Be(
                new Shown
                {
                    Title = "Made Up Collection",
                    Poster = "/collection-poster.jpg",
                    Backdrop = "/collection-backdrop.jpg",
                    Logo = null,
                    Overview = "About the made up collection.",
                    ColorPalette = "",
                    HaveItems = 1,
                    NumberOfItems = 2,
                }
            );
        row.Id.Should().Be(CollectionId.ToString());
        row.LastPlayed.Should().Be("2026-12-03T10:00:00.0000000Z");
    }

    [Fact]
    public async Task AsCardRow_Movie_ReturnsTheFieldsOfItsContinueCard()
    {
        await using MediaContext context = _database.CreateDbContext();

        TitleCardRow card = await context
            .Movies.Where(movie => movie.Id == FilmId)
            .AsCardRow("en")
            .SingleAsync();

        Face(card).Should().Be(Face(await ContinueRowOf(MediaTypes.MovieMediaType)));
    }

    [Fact]
    public async Task AsCardRow_Show_ReturnsTheFieldsOfItsContinueCard()
    {
        await using MediaContext context = _database.CreateDbContext();

        TitleCardRow card = await context
            .Tvs.Where(show => show.Id == ShowId)
            .AsCardRow("en")
            .SingleAsync();

        Face(card).Should().Be(Face(await ContinueRowOf(MediaTypes.TvMediaType)));
    }

    [Fact]
    public async Task AsCardRow_Collection_ReturnsTheFieldsOfItsContinueCard()
    {
        await using MediaContext context = _database.CreateDbContext();

        TitleCardRow card = await context
            .Collections.Where(collection => collection.Id == CollectionId)
            .AsCardRow("en")
            .SingleAsync();

        card.Kind.Should().Be(MediaTypes.CollectionMediaType);
        Face(card).Should().Be(Face(await ContinueRowOf(MediaTypes.CollectionMediaType)));
    }
}
