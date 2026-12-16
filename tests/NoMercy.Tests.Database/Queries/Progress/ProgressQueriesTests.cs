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
using NoMercy.Database.Queries.Progress;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Database.Queries.Progress;

/// <summary>The watch page starts a movie where the user stopped (SPEC 12.2, start_at_s).</summary>
[Trait("Category", "Unit")]
public class ProgressQueriesTests : IDisposable
{
    private static readonly Guid SomeoneElse = Guid.Parse("00000000-0000-4000-8000-000000000002");

    private readonly BudgetDatabase _database = new(movies: 2, shows: 0);

    public ProgressQueriesTests()
    {
        using MediaContext context = _database.CreateDbContext();
        context.UserData.AddRange(
            Played(BudgetDatabase.Caller, seconds: 120, playedAt: "2026-12-01T10:00:00.0000000Z"),
            Played(BudgetDatabase.Caller, seconds: 426, playedAt: "2026-12-09T10:00:00.0000000Z"),
            Played(SomeoneElse, seconds: 3000, playedAt: "2026-12-10T10:00:00.0000000Z")
        );
        context.SaveChanges();
        _database.Budget.Clear();
    }

    private static NoMercy.Database.Models.Users.UserData Played(
        Guid user,
        int seconds,
        string playedAt
    ) =>
        new()
        {
            UserId = user,
            MovieId = 1001,
            VideoFileId = Ulid.NewUlid(),
            Type = "movie",
            Time = seconds,
            LastPlayedDate = playedAt,
        };

    private ProgressQueries Queries => new(_database.Viewing());

    [Fact]
    public async Task A_movie_gives_the_position_of_the_users_last_play()
    {
        (await Queries.MovieSeconds(BudgetDatabase.Caller, 1001, default)).Should().Be(426);
    }

    [Fact]
    public async Task A_movie_the_user_never_played_gives_zero()
    {
        (await Queries.MovieSeconds(BudgetDatabase.Caller, 1002, default)).Should().Be(0);
    }

    [Fact]
    public async Task The_read_is_one_command()
    {
        await Queries.MovieSeconds(BudgetDatabase.Caller, 1001, default);

        _database.Budget.Commands.Should().HaveCount(1);
    }

    public void Dispose()
    {
        _database.Dispose();
        GC.SuppressFinalize(this);
    }
}
