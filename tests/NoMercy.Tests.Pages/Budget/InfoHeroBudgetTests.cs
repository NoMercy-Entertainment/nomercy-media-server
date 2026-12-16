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
using NoMercy.Database.Queries.Titles;
using NoMercy.NmSystem.Domain;
using NoMercy.Tests.Database.Queries.Budget;
using NoMercy.Tests.Pages.Media;
using Xunit;

namespace NoMercy.Tests.Pages.Budget;

/// <summary>The hero of an info page reads its title, facts, like, watch list, rating and counts in one SQL command.</summary>
[Trait("Category", "Budget")]
public sealed class InfoHeroBudgetTests
{
    private static async Task<IReadOnlyList<SentCommand>> HeroCommands(string kind, int id)
    {
        QueryBudget budget = InfoBaselineCatalog.Catalog.Budget;
        TitleInfoQueries queries = new(InfoBaselineCatalog.Catalog.Viewing());
        budget.Clear();

        InfoHeroRow? hero = await queries.Hero(kind, id, default);

        hero.Should().NotBeNull();
        return budget.Commands;
    }

    private static int HeroDataCommands(IEnumerable<SentCommand> commands, string[] tables) =>
        commands.Count(command => tables.Any(table => command.Sql.Contains($"\"{table}\"")));

    private static readonly string[] MovieData =
    [
        "WatchListItems",
        "MovieUser",
        "CertificationMovie",
    ];

    private static readonly string[] ShowData = ["WatchListItems", "TvUser", "CertificationTv"];

    [Fact]
    public async Task Hero_Movie_ReadsTitleLikeWatchListAndRatingInOneCommand()
    {
        IReadOnlyList<SentCommand> commands = await HeroCommands(
            MediaTypes.MovieMediaType,
            InfoBaselineCatalog.FullFilmId
        );

        HeroDataCommands(commands, MovieData).Should().Be(1);
        HeroDataCommands(commands.Take(1), MovieData).Should().Be(1);
    }

    [Fact]
    public async Task Hero_Show_ReadsTitleLikeWatchListRatingAndHaveOfTotalInOneCommand()
    {
        IReadOnlyList<SentCommand> commands = await HeroCommands(
            MediaTypes.TvMediaType,
            InfoBaselineCatalog.ShowId
        );

        HeroDataCommands(commands, ShowData).Should().Be(1);
        HeroDataCommands(commands.Take(1), ShowData).Should().Be(1);
    }

    [Fact]
    public async Task Hero_Show_HaveOfTotalComesFromThatOneCommand()
    {
        QueryBudget budget = InfoBaselineCatalog.Catalog.Budget;
        TitleInfoQueries queries = new(InfoBaselineCatalog.Catalog.Viewing());
        budget.Clear();

        InfoHeroRow? hero = await queries.Hero(
            MediaTypes.TvMediaType,
            InfoBaselineCatalog.ShowId,
            default
        );

        hero!.Title.HaveItems.Should().Be(1);
        hero.Facts.EpisodeCount.Should().Be(InfoBaselineCatalog.Episodes);
        budget.Commands[0].Sql.Should().Contain("\"Episodes\"");
    }

    [Fact]
    public async Task Hero_Movie_SendsTheCountedNumberOfCommands()
    {
        IReadOnlyList<SentCommand> commands = await HeroCommands(
            MediaTypes.MovieMediaType,
            InfoBaselineCatalog.FullFilmId
        );

        commands.Should().HaveCount(15);
    }

    [Fact]
    public async Task Hero_Show_SendsTheCountedNumberOfCommands()
    {
        IReadOnlyList<SentCommand> commands = await HeroCommands(
            MediaTypes.TvMediaType,
            InfoBaselineCatalog.ShowId
        );

        commands.Should().HaveCount(18);
    }
}
