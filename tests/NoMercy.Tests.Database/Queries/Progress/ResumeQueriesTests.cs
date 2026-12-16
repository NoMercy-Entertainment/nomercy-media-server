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
using NoMercy.Database.Models.Users;
using NoMercy.Database.Queries.Progress;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Database.Queries.Progress;

/// <summary>The watch page of a show, a collection and a special carries on where today's playlist does.</summary>
[Trait("Category", "Unit")]
public class ResumeQueriesTests : IDisposable
{
    private const int Rollover = 90;
    private const int Show = 2001;
    private const int FirstEpisode = 20010;
    private const int SecondEpisode = 20011;
    private const int ThirdEpisode = 20012;
    private const int Extra = 20019;
    private const int Collection = 500;
    private const int OlderFilm = 1002;
    private const int NewerFilm = 1001;

    private static readonly Ulid Special = Ulid.Parse("01JZ0000000000000000000009");
    private static readonly Guid SomeoneElse = Guid.Parse("00000000-0000-4000-8000-000000000002");

    private readonly BudgetDatabase _database = new(movies: 2, shows: 1);
    private readonly Dictionary<int, Ulid> _episodeFile = [];
    private readonly Dictionary<int, Ulid> _movieFile = [];

    public ResumeQueriesTests()
    {
        using MediaContext context = _database.CreateDbContext();

        // The seed gives the first episode a file with no known length; the others are 40 minutes.
        context.Episodes.Add(
            new()
            {
                Id = ThirdEpisode,
                TvId = Show,
                SeasonNumber = 1,
                EpisodeNumber = 3,
                Title = "Three",
            }
        );
        context.Episodes.Add(
            new()
            {
                Id = Extra,
                TvId = Show,
                SeasonNumber = 0,
                EpisodeNumber = 1,
                Title = "Extra",
            }
        );
        AddEpisodeFile(context, SecondEpisode);
        AddEpisodeFile(context, ThirdEpisode);
        AddEpisodeFile(context, Extra);

        context.Movies.Single(movie => movie.Id == OlderFilm).ReleaseDate = new(2001, 1, 1);
        context.Movies.Single(movie => movie.Id == NewerFilm).ReleaseDate = new(2005, 1, 1);
        context.Collections.Add(
            new()
            {
                Id = Collection,
                Title = "Made-up films",
                LibraryId = BudgetDatabase.FilmsId,
            }
        );
        context.CollectionMovie.AddRange(new(Collection, NewerFilm), new(Collection, OlderFilm));

        context.Specials.Add(new() { Id = Special, Title = "Made-up special" });
        context.SpecialItems.AddRange(
            new()
            {
                SpecialId = Special,
                Order = 1,
                MovieId = NewerFilm,
            },
            new()
            {
                SpecialId = Special,
                Order = 2,
                EpisodeId = FirstEpisode,
            }
        );
        context.SaveChanges();

        _episodeFile[FirstEpisode] = context
            .VideoFiles.Single(file => file.EpisodeId == FirstEpisode)
            .Id;
        _movieFile[OlderFilm] = context.VideoFiles.Single(file => file.MovieId == OlderFilm).Id;
        _movieFile[NewerFilm] = context.VideoFiles.Single(file => file.MovieId == NewerFilm).Id;
        _database.Budget.Clear();
    }

    private void AddEpisodeFile(MediaContext context, int episode)
    {
        VideoFile file = new()
        {
            Id = Ulid.NewUlid(),
            EpisodeId = episode,
            Duration = "00:40:00",
            Folder = "/s",
            HostFolder = "/s",
            Filename = $"e-{episode}.mkv",
            Languages = "en",
            Quality = "1080p",
            Share = "s",
        };
        context.VideoFiles.Add(file);
        _episodeFile[episode] = file.Id;
    }

    private void Played(Ulid file, string type, int seconds, string playedAt, Guid? user = null)
    {
        using MediaContext context = _database.CreateDbContext();
        context.UserData.Add(
            new UserData
            {
                UserId = user ?? BudgetDatabase.Caller,
                VideoFileId = file,
                Type = type,
                Time = seconds,
                LastPlayedDate = playedAt,
            }
        );
        context.SaveChanges();
        _database.Budget.Clear();
    }

    private ProgressQueries Queries => new(_database.Viewing());

    [Fact]
    public async Task A_show_never_played_starts_at_its_first_episode()
    {
        ResumePoint? point = await Queries.ShowResume(
            BudgetDatabase.Caller,
            Show,
            Rollover,
            default
        );

        point.Should().Be(new ResumePoint(FirstEpisode, 0));
    }

    [Fact]
    public async Task A_show_carries_on_in_the_episode_played_last_at_its_second_in_one_command()
    {
        Played(_episodeFile[FirstEpisode], "tv", 900, "2026-12-01T10:00:00.0000000Z");
        Played(_episodeFile[SecondEpisode], "tv", 600, "2026-12-09T10:00:00.0000000Z");
        Played(_episodeFile[ThirdEpisode], "tv", 60, "2026-12-10T10:00:00.0000000Z", SomeoneElse);

        ResumePoint? point = await Queries.ShowResume(
            BudgetDatabase.Caller,
            Show,
            Rollover,
            default
        );

        point.Should().Be(new ResumePoint(SecondEpisode, 600));
        _database.Budget.Commands.Should().HaveCount(1);
    }

    [Fact]
    public async Task A_show_whose_last_episode_played_is_past_the_rollover_starts_the_next_one_fresh()
    {
        Played(_episodeFile[SecondEpisode], "tv", 2300, "2026-12-09T10:00:00.0000000Z");

        ResumePoint? point = await Queries.ShowResume(
            BudgetDatabase.Caller,
            Show,
            Rollover,
            default
        );

        point.Should().Be(new ResumePoint(ThirdEpisode, 0));
    }

    [Fact]
    public async Task The_extras_of_a_show_come_after_its_last_episode()
    {
        Played(_episodeFile[ThirdEpisode], "tv", 2300, "2026-12-09T10:00:00.0000000Z");

        ResumePoint? point = await Queries.ShowResume(
            BudgetDatabase.Caller,
            Show,
            Rollover,
            default
        );

        point.Should().Be(new ResumePoint(Extra, 0));
    }

    [Fact]
    public async Task A_collection_carries_on_in_the_film_played_last_as_a_collection_in_one_command()
    {
        Played(_movieFile[NewerFilm], "collection", 300, "2026-12-01T10:00:00.0000000Z");
        Played(_movieFile[OlderFilm], "movie", 999, "2026-12-09T10:00:00.0000000Z");

        ResumePoint? point = await Queries.CollectionResume(
            BudgetDatabase.Caller,
            Collection,
            Rollover,
            default
        );

        point.Should().Be(new ResumePoint(NewerFilm, 300));
        _database.Budget.Commands.Should().HaveCount(1);
    }

    [Fact]
    public async Task A_collection_never_played_starts_at_its_oldest_film()
    {
        ResumePoint? point = await Queries.CollectionResume(
            BudgetDatabase.Caller,
            Collection,
            Rollover,
            default
        );

        point.Should().Be(new ResumePoint(OlderFilm, 0));
    }

    [Fact]
    public async Task A_special_carries_on_in_the_item_played_last_in_one_command()
    {
        Played(_episodeFile[FirstEpisode], "tv", 100, "2026-12-09T10:00:00.0000000Z");

        ResumePoint? point = await Queries.SpecialResume(
            BudgetDatabase.Caller,
            Special,
            Rollover,
            default
        );

        point.Should().Be(new ResumePoint(FirstEpisode, 100));
        _database.Budget.Commands.Should().HaveCount(1);
    }

    [Fact]
    public async Task A_special_never_played_starts_at_its_first_item()
    {
        ResumePoint? point = await Queries.SpecialResume(
            BudgetDatabase.Caller,
            Special,
            Rollover,
            default
        );

        point.Should().Be(new ResumePoint(NewerFilm, 0));
    }

    public void Dispose()
    {
        _database.Dispose();
        GC.SuppressFinalize(this);
    }
}
