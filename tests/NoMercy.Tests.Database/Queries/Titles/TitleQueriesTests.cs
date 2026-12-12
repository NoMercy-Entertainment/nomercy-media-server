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
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Queries.Titles;
using NoMercy.NmSystem.Domain;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Database.Queries.Titles;

[Trait("Category", "Budget")]
public sealed class TitleQueriesTests : IDisposable
{
    private const int WithTextless = 5101;
    private const int WithoutTextless = 5102;
    private const int WithoutDutch = 5103;

    private readonly BudgetDatabase _database = new(movies: 0, shows: 0, extra: Seed);
    private readonly TitleQueries _queries;

    public TitleQueriesTests() => _queries = new(_database);

    public void Dispose() => _database.Dispose();

    // Film 5101: a textless poster with a low vote beside an English poster with a high vote.
    // Film 5102: a Dutch poster and logo with a low vote beside English ones with a high vote.
    // Film 5103: English and French art only, the French with the highest vote.
    private static void Seed(MediaContext context)
    {
        foreach (int id in new[] { WithTextless, WithoutTextless, WithoutDutch })
            context.Movies.Add(
                new Movie
                {
                    Id = id,
                    Title = $"Film {id}",
                    TitleSort = $"film {id}",
                    LibraryId = BudgetDatabase.FilmsId,
                }
            );

        context.Images.AddRange(
            Art(1, WithTextless, "poster", null, 3.0),
            Art(2, WithTextless, "poster", "en", 9.0),
            Art(3, WithoutTextless, "poster", "nl", 2.0),
            Art(4, WithoutTextless, "poster", "en", 9.0),
            Art(5, WithoutTextless, "logo", "nl", 2.0),
            Art(6, WithoutTextless, "logo", "en", 9.0),
            Art(7, WithoutDutch, "poster", "fr", 10.0),
            Art(8, WithoutDutch, "poster", "en", 5.0)
        );
    }

    private static Image Art(int id, int movieId, string type, string? language, double vote) =>
        new()
        {
            Id = id,
            MovieId = movieId,
            Type = type,
            Iso6391 = language,
            VoteAverage = vote,
            FilePath = $"/{type}-{id}.jpg",
        };

    [Fact]
    public async Task HeroArt_ATextlessPosterExists_LeadsWithItAndSaysSo()
    {
        HeroArt art = await _queries.HeroArt(
            MediaTypes.MovieMediaType,
            WithTextless,
            "nl",
            CancellationToken.None
        );

        art.Poster.Should().Be("/poster-1.jpg");
        art.PosterIsTextless.Should().BeTrue();
    }

    [Fact]
    public async Task HeroArt_NoTextlessPoster_TakesTheLanguageBeforeAHigherVotedEnglishOne()
    {
        HeroArt art = await _queries.HeroArt(
            MediaTypes.MovieMediaType,
            WithoutTextless,
            "nl",
            CancellationToken.None
        );

        art.Poster.Should().Be("/poster-3.jpg");
        art.PosterIsTextless.Should().BeFalse();
    }

    [Fact]
    public async Task HeroArt_NoPosterInTheLanguage_FallsBackToEnglishBeforeAHigherVotedOther()
    {
        HeroArt art = await _queries.HeroArt(
            MediaTypes.MovieMediaType,
            WithoutDutch,
            "nl",
            CancellationToken.None
        );

        art.Poster.Should().Be("/poster-8.jpg");
    }

    [Fact]
    public async Task HeroArt_LogosInTheLanguageAndEnglish_TakesTheLanguage()
    {
        HeroArt art = await _queries.HeroArt(
            MediaTypes.MovieMediaType,
            WithoutTextless,
            "nl",
            CancellationToken.None
        );

        art.Logo.Should().Be("/logo-5.jpg");
    }
}
