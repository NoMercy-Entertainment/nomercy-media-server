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
using NoMercy.Database.Models.Media;
using NoMercy.Database.Queries.Continue;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Database.Queries.Continue;

/// <summary>A continue card shows the best voted English logo, as today's home does (the TV hero follows the card in focus).</summary>
[Trait("Category", "Unit")]
public sealed class ContinueQueriesLogoTests : IDisposable
{
    private const int FilmId = 1001;

    private readonly BudgetDatabase _database = new(movies: 1, shows: 0);

    // The film has a Russian logo stored first, its English logo with no vote, and an English logo with a high vote.
    public ContinueQueriesLogoTests()
    {
        using MediaContext context = _database.CreateDbContext();
        context.Images.AddRange(
            Logo(900, "ru", 9.9, "/logo-russian.png"),
            Logo(911, "en", 8.5, "/logo-english-high.png")
        );
        context.UserData.Add(
            new()
            {
                UserId = BudgetDatabase.Caller,
                MovieId = FilmId,
                VideoFileId = Ulid.NewUlid(),
                Type = "movie",
                Time = 60,
                LastPlayedDate = "2026-12-01T10:00:00.0000000Z",
            }
        );
        context.SaveChanges();
    }

    public void Dispose() => _database.Dispose();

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

    [Fact]
    public async Task A_continue_movie_card_takes_the_best_voted_English_logo()
    {
        List<ContinueRow> rows = await new ContinueQueries(_database).ForUser(
            BudgetDatabase.Caller,
            default
        );

        rows.Should().ContainSingle().Which.Logo.Should().Be("/logo-english-high.png");
    }
}
