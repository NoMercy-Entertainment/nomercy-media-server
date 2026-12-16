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

    private static List<SentCommand> Reading(IEnumerable<SentCommand> commands, string table) =>
        [.. commands.Where(command => command.Sql.Contains($"\"{table}\""))];

    [Fact]
    public async Task Hero_Movie_ReadsLikeWatchListAndRatingInTheCommandOfTheTitle()
    {
        IReadOnlyList<SentCommand> commands = await HeroCommands(
            MediaTypes.MovieMediaType,
            InfoBaselineCatalog.FullFilmId
        );

        foreach (string table in new[] { "WatchListItems", "MovieUser", "CertificationMovie" })
            Reading(commands, table).Should().Equal(commands[0]);
    }

    [Fact]
    public async Task Hero_Show_ReadsLikeWatchListAndRatingInTheCommandOfTheTitle()
    {
        IReadOnlyList<SentCommand> commands = await HeroCommands(
            MediaTypes.TvMediaType,
            InfoBaselineCatalog.ShowId
        );

        foreach (string table in new[] { "WatchListItems", "TvUser", "CertificationTv" })
            Reading(commands, table).Should().Equal(commands[0]);
    }
}
