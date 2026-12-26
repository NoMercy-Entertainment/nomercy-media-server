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
using NoMercy.Database.Models.Playlists;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Queries.Overview;
using NoMercy.Database.Queries.Titles;
using NoMercy.NmSystem.Domain;
using NoMercy.NmSystem.Testing;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Database.Queries.Overview;

[Trait("Category", "Budget")]
public sealed class OverviewQueriesTests : IDisposable
{
    private static readonly string[] CardColumns =
    [
        "Kind",
        "TitleId",
        "SpecialId",
        "ListId",
        "Title",
        "TitleSort",
        "Overview",
        "Poster",
        "Backdrop",
        "Logo",
        "ColorPalette",
        "HaveItems",
        "NumberOfItems",
    ];

    private static readonly string[] TitleColumns =
    [
        "Kind",
        "Id",
        "Title",
        "TitleSort",
        "Overview",
        "Poster",
        "Backdrop",
        "Logo",
        "ColorPalette",
        "HaveItems",
        "NumberOfItems",
        "LibraryId",
        "Added",
    ];

    private static readonly Guid Other = Guid.Parse("00000000-0000-4000-8000-000000000002");
    private static readonly Ulid Hidden = Ulid.Parse("01JZ0000000000000000000009");
    private static readonly Ulid Liked = Ulid.Parse("01JZ0000000000000000000101");
    private static readonly Ulid Unplayable = Ulid.Parse("01JZ0000000000000000000102");
    private static readonly Guid Weekend = Guid.Parse("00000000-0000-4000-8000-000000000101");

    private readonly BudgetDatabase _database = new(extra: Seed);
    private readonly OverviewQueries _queries;

    public OverviewQueriesTests() => _queries = new(_database.Viewing());

    public void Dispose() => _database.Dispose();

    // Liked by the caller: film 1001, show 2001, collection 1 and special Liked; film 7000 has no file.
    // Decoys: likes of another user, a collection in a hidden library, one with no file, a list of another user.
    private static void Seed(MediaContext context)
    {
        Movie noFile = new()
        {
            Id = 7000,
            Title = "No File",
            TitleSort = "no file",
            LibraryId = BudgetDatabase.FilmsId,
        };
        context.Movies.Add(noFile);
        context.MovieUser.AddRange(
            new(1001, BudgetDatabase.Caller),
            new(7000, BudgetDatabase.Caller),
            new(1002, Other)
        );
        context.TvUser.AddRange(new(2001, BudgetDatabase.Caller), new(2002, Other));

        context.Collections.AddRange(
            new Collection
            {
                Id = 1,
                Title = "Alpha Collection",
                TitleSort = "alpha",
                LibraryId = BudgetDatabase.FilmsId,
            },
            new Collection
            {
                Id = 2,
                Title = "Hidden Collection",
                TitleSort = "hidden",
                LibraryId = Hidden,
            },
            new Collection
            {
                Id = 3,
                Title = "Empty Collection",
                TitleSort = "empty",
                LibraryId = BudgetDatabase.FilmsId,
            }
        );
        context.CollectionMovie.AddRange(new(1, 1001), new(1, 1002), new(2, 9000), new(3, 7000));
        context.CollectionUser.AddRange(
            new(1, BudgetDatabase.Caller),
            new(3, BudgetDatabase.Caller)
        );

        context.Specials.AddRange(
            new Special
            {
                Id = Liked,
                Title = "Made Up Special",
                TitleSort = "made up special",
                Order = 1,
            },
            new Special
            {
                Id = Unplayable,
                Title = "No File Special",
                TitleSort = "no file special",
            }
        );
        context.SpecialItems.AddRange(
            new SpecialItem
            {
                Id = 1,
                SpecialId = Liked,
                MovieId = 1001,
                Order = 1,
            },
            new SpecialItem
            {
                Id = 2,
                SpecialId = Liked,
                EpisodeId = 20010,
                Order = 2,
            },
            new SpecialItem
            {
                Id = 3,
                SpecialId = Unplayable,
                MovieId = 7000,
                Order = 1,
            }
        );
        context.SpecialUser.AddRange(
            new(Liked, BudgetDatabase.Caller),
            new(Unplayable, BudgetDatabase.Caller)
        );

        context.UserPlaylists.AddRange(
            new UserPlaylist
            {
                Id = Weekend,
                Name = "Weekend",
                Cover = "/weekend.jpg",
                UserId = BudgetDatabase.Caller,
            },
            new UserPlaylist { Name = "Not Mine", UserId = Other }
        );
        context.PlaylistItems.AddRange(
            new PlaylistItem
            {
                UserPlaylistId = Weekend,
                Kind = PlaylistItemKind.Movie,
                MovieId = 1001,
                Order = 1,
            },
            new PlaylistItem
            {
                UserPlaylistId = Weekend,
                Kind = PlaylistItemKind.Tv,
                TvId = 2001,
                Order = 2,
            }
        );
    }

    [Fact]
    public async Task RandomTitles_ForTheCaller_IsOneVisibleMovieAndOneVisibleShowInOneQuery()
    {
        List<TitleCardRow> rows = await _queries.RandomTitles(
            "en",
            pick: null,
            CancellationToken.None
        );

        rows.Select(row => row.Kind)
            .Should()
            .BeEquivalentTo([MediaTypes.MovieMediaType, MediaTypes.TvMediaType]);
        rows.Select(row => row.Id).Should().NotContain([9000, 7000]);
        _database.Budget.AssertWithin(TitleColumns, 2);
    }

    [Fact]
    public async Task RandomTitles_WithTheTestSeed_PicksTheSameTitlesEachTime()
    {
        RandomSeed.Value = 7;
        try
        {
            List<int>[] picks =
            [
                await RandomTitleIds(),
                await RandomTitleIds(),
                await RandomTitleIds(),
                await RandomTitleIds(),
            ];

            picks.Should().AllBeEquivalentTo(picks[0]);
        }
        finally
        {
            RandomSeed.Value = null;
        }
    }

    [Fact]
    public async Task RandomTitles_WithTheSamePick_AreTheSameTitles()
    {
        for (int pick = 1; pick <= 8; pick++)
            (await RandomTitleIds(pick)).Should().Equal(await RandomTitleIds(pick));
    }

    private async Task<List<int>> RandomTitleIds(int? pick = null) =>
        [
            .. (await _queries.RandomTitles("en", pick, CancellationToken.None)).Select(row =>
                row.Id
            ),
        ];

    [Fact]
    public async Task RandomTitles_ForAUserWithNoLibrary_IsEmpty()
    {
        Guid outsider = Guid.NewGuid();

        List<TitleCardRow> rows = await new OverviewQueries(
            _database.Viewing(outsider)
        ).RandomTitles("en", pick: null, CancellationToken.None);

        rows.Should().BeEmpty();
    }

    [Fact]
    public async Task Favorites_AreThePlayableLikesOfTheCallerInTwoQueries()
    {
        List<OverviewCardRow> rows = await _queries.Favorites(
            BudgetDatabase.Caller,
            "en",
            CancellationToken.None
        );

        rows.Select(row => (row.Kind, row.Id))
            .Should()
            .BeEquivalentTo([
                (MediaTypes.MovieMediaType, "1001"),
                (MediaTypes.TvMediaType, "2001"),
                (MediaTypes.CollectionMediaType, "1"),
                (MediaTypes.SpecialMediaType, Liked.ToString()),
            ]);

        // The titles in one query and the specials in one: no unused column, and only the rows built.
        IReadOnlyList<SentCommand> sent = _database.Budget.Commands;
        sent.Should().HaveCount(2);
        sent.SelectMany(command => command.Columns).Should().BeSubsetOf(CardColumns);
        sent.Sum(command => command.RowsRead).Should().Be(4);
    }

    [Fact]
    public async Task Favorites_ACollectionCountsItsMoviesWithAFile()
    {
        List<OverviewCardRow> rows = await _queries.Favorites(
            BudgetDatabase.Caller,
            "en",
            CancellationToken.None
        );

        OverviewCardRow collection = rows.Single(row => row.Kind == MediaTypes.CollectionMediaType);
        (collection.HaveItems, collection.NumberOfItems).Should().Be((2, 2));
    }

    [Fact]
    public async Task Playlists_AreTheListsOfTheCallerWithTheirItemCountInOneQuery()
    {
        List<OverviewCardRow> rows = await _queries.Playlists(
            BudgetDatabase.Caller,
            CancellationToken.None
        );

        OverviewCardRow list = rows.Should().ContainSingle().Subject;
        (list.Kind, list.Id, list.Title, list.Poster, list.NumberOfItems, list.HaveItems)
            .Should()
            .Be(
                (OverviewCardRow.PlaylistKind, Weekend.ToString(), "Weekend", "/weekend.jpg", 2, 2)
            );
        _database.Budget.AssertWithin(CardColumns, 1);
    }

    [Fact]
    public async Task Collections_AreTheVisibleCollectionsWithAPlayableMovieInOneQuery()
    {
        List<OverviewCardRow> rows = await _queries.Collections("en", 10, CancellationToken.None);

        rows.Select(row => row.Id).Should().Equal("1");
        _database.Budget.AssertWithin(CardColumns, 1);
    }

    [Fact]
    public async Task Collections_TakeNoMoreThanAsked()
    {
        List<OverviewCardRow> rows = await _queries.Collections("en", 0, CancellationToken.None);

        rows.Should().BeEmpty();
    }

    [Fact]
    public async Task Specials_AreTheSpecialsWithAPlayableItemInOneQuery()
    {
        List<OverviewCardRow> rows = await _queries.Specials(10, CancellationToken.None);

        OverviewCardRow special = rows.Should().ContainSingle().Subject;
        (special.Id, special.HaveItems, special.NumberOfItems)
            .Should()
            .Be((Liked.ToString(), 2, 2));
        _database.Budget.AssertWithin(CardColumns, 1);
    }
}
