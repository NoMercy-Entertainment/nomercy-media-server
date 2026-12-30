// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using NoMercy.Database;
using NoMercy.Database.Models.Common;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Music;
using NoMercy.Database.Queries.Seeds;

namespace NoMercy.Tests.Database.Queries;

public sealed class CatalogSeedQueriesTests
{
    private const string First = "First";
    private const string Second = "Second";
    private const string CountryCode = "XZ";
    private const string LanguageCode = "xx";
    private const int GenreId = 42;

    private static async Task<TRow> ConflictAsync<TRow>(
        Func<MediaContext, IEnumerable<TRow>, Task> store,
        Func<string, TRow> row,
        params object[] parents
    )
        where TRow : class
    {
        using InMemoryMedia media = new(parents);
        await using MediaContext context = media.CreateDbContext();
        await store(context, [row(First)]);
        await store(context, [row(Second)]);
        return await context.Set<TRow>().AsNoTracking().SingleAsync();
    }

    private static Country CountryRow(string name) =>
        new()
        {
            Iso31661 = CountryCode,
            EnglishName = name,
            NativeName = name,
        };

    private static Language LanguageRow(string name) =>
        new()
        {
            Iso6391 = LanguageCode,
            Name = name,
            EnglishName = name,
        };

    private static Genre GenreRow(string name) => new() { Id = GenreId, Name = name };

    [Fact]
    public async Task Country_seed_keeps_both_stored_names()
    {
        Country stored = await ConflictAsync<Country>(
            CatalogSeedQueries.StoreCountryRowsAsync,
            CountryRow
        );
        stored.EnglishName.Should().Be(First);
        stored.NativeName.Should().Be(First);
    }

    [Fact]
    public async Task Language_seed_keeps_both_stored_names()
    {
        Language stored = await ConflictAsync<Language>(
            CatalogSeedQueries.StoreLanguageRowsAsync,
            LanguageRow
        );
        stored.Name.Should().Be(First);
        stored.EnglishName.Should().Be(First);
    }

    [Fact]
    public async Task Genre_seed_keeps_the_stored_name()
    {
        Genre stored = await ConflictAsync<Genre>(CatalogSeedQueries.StoreGenreRowsAsync, GenreRow);
        stored.Name.Should().Be(First);
    }

    [Fact]
    public async Task Music_genre_seed_keeps_the_stored_name()
    {
        Guid id = Guid.NewGuid();
        MusicGenre stored = await ConflictAsync<MusicGenre>(
            CatalogSeedQueries.StoreMusicGenreRowsAsync,
            name => new() { Id = id, Name = name }
        );
        stored.Name.Should().Be(First);
    }

    [Fact]
    public async Task Certification_seed_keeps_the_stored_meaning_and_order()
    {
        int order = 0;
        Certification stored = await ConflictAsync<Certification>(
            CatalogSeedQueries.StoreCertificationRowsAsync,
            meaning =>
                new()
                {
                    Iso31661 = CountryCode,
                    Rating = "Example",
                    Meaning = meaning,
                    Order = ++order,
                },
            CountryRow(First)
        );
        stored.Meaning.Should().Be(First);
        stored.Order.Should().Be(1);
    }

    [Fact]
    public async Task Translation_seed_keeps_the_stored_name_for_the_genre_and_language()
    {
        Translation stored = await ConflictAsync<Translation>(
            CatalogSeedQueries.StoreTranslationsAsync,
            name =>
                new()
                {
                    Iso6391 = LanguageCode,
                    GenreId = GenreId,
                    Name = name,
                },
            GenreRow(First),
            LanguageRow(First)
        );
        stored.Name.Should().Be(First);
    }

    [Fact]
    public async Task Anime_theme_is_staged_until_the_seed_saves()
    {
        using InMemoryMedia media = new();
        await using MediaContext context = media.CreateDbContext();
        AnimeSeedQueries.AddTheme(context, First, Second);
        (await context.AnimeThemes.AsNoTracking().CountAsync()).Should().Be(0);
        await context.SaveChangesAsync();
        (await context.AnimeThemes.AsNoTracking().SingleAsync()).Description.Should().Be(Second);
    }

    [Fact]
    public async Task Demographic_is_saved_under_the_supplied_name()
    {
        using InMemoryMedia media = new();
        await using MediaContext context = media.CreateDbContext();
        AnimeSeedQueries.AddDemographic(context, First);
        await context.SaveChangesAsync();
        (await AnimeSeedQueries.DemographicsAsync(context)).Should().Equal(First);
    }
}
