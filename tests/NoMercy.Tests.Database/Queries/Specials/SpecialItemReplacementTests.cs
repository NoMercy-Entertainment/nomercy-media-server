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
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Models.Users;
using NoMercy.Database.Queries.Specials;
using Xunit;

namespace NoMercy.Tests.Database.Queries.Specials;

public sealed class SpecialItemReplacementTests : IDisposable
{
    private const int FirstMovieId = 4101;
    private const int SecondMovieId = 4102;
    private const int ThirdMovieId = 4103;

    private readonly Ulid _specialId = Ulid.NewUlid();
    private readonly Ulid _libraryId = Ulid.NewUlid();
    private readonly InMemoryMedia _media;
    private readonly SpecialEdits _edits;

    public SpecialItemReplacementTests()
    {
        _media = new();
        _media.Seed(SeedSpecialWithTwoItemsAndProgress);
        EnableForeignKeys();
        _edits = new(_media);
    }

    [Fact]
    public async Task ReplaceSpecialItemsAsync_ItemStays_KeepsItsRowAndItsUserProgress()
    {
        List<SpecialItemReplacement> replacement =
        [
            new("movie", FirstMovieId, 5),
            new("movie", ThirdMovieId, 6),
        ];

        bool replaced = await _edits.ReplaceSpecialItemsAsync(_specialId, replacement);

        replaced.Should().BeTrue();
        await using MediaContext context = _media.CreateDbContext();
        List<SpecialItem> items = await context
            .SpecialItems.AsNoTracking()
            .Where(item => item.SpecialId == _specialId)
            .OrderBy(item => item.Order)
            .ToListAsync();
        items.Select(item => item.MovieId).Should().Equal(FirstMovieId, ThirdMovieId);
        items[0].Id.Should().Be(1);
        items[0].Order.Should().Be(5);
        (await context.UserData.CountAsync(data => EF.Property<int?>(data, "SpecialItemId") == 1))
            .Should()
            .Be(1);
    }

    [Fact]
    public async Task ReplaceSpecialItemsAsync_ItemLeaves_RemovesItsUserProgress()
    {
        await _edits.ReplaceSpecialItemsAsync(_specialId, [new("movie", FirstMovieId, 1)]);

        await using MediaContext context = _media.CreateDbContext();
        (await context.UserData.CountAsync(data => EF.Property<int?>(data, "SpecialItemId") == 2))
            .Should()
            .Be(0);
        (await context.SpecialItems.CountAsync(item => item.MovieId == SecondMovieId))
            .Should()
            .Be(0);
    }

    [Fact]
    public async Task ReplaceSpecialItemsAsync_SameMediaTwice_ThrowsAndKeepsTheOldItems()
    {
        List<SpecialItemReplacement> replacement =
        [
            new("movie", FirstMovieId, 1),
            new("movie", FirstMovieId, 2),
        ];

        Func<Task> replace = () => _edits.ReplaceSpecialItemsAsync(_specialId, replacement);

        await replace.Should().ThrowAsync<DbUpdateException>();
        await using MediaContext context = _media.CreateDbContext();
        List<SpecialItem> items = await context
            .SpecialItems.AsNoTracking()
            .Where(item => item.SpecialId == _specialId)
            .OrderBy(item => item.Id)
            .ToListAsync();
        items.Select(item => item.MovieId).Should().Equal(FirstMovieId, SecondMovieId);
    }

    public void Dispose() => _media.Dispose();

    private void SeedSpecialWithTwoItemsAndProgress(MediaContext context)
    {
        context.Specials.Add(new() { Id = _specialId, Title = "Made Up Special" });
        foreach (int movieId in new[] { FirstMovieId, SecondMovieId, ThirdMovieId })
            context.Movies.Add(
                new Movie
                {
                    Id = movieId,
                    Title = $"Film {movieId}",
                    TitleSort = $"film {movieId}",
                    LibraryId = _libraryId,
                }
            );

        context.SpecialItems.AddRange(
            ItemWithProgress(id: 1, movieId: FirstMovieId, order: 1),
            ItemWithProgress(id: 2, movieId: SecondMovieId, order: 2)
        );
    }

    private SpecialItem ItemWithProgress(int id, int movieId, int order) =>
        new()
        {
            Id = id,
            SpecialId = _specialId,
            MovieId = movieId,
            Order = order,
            UserData =
            [
                new UserData
                {
                    UserId = Guid.NewGuid(),
                    VideoFileId = Ulid.NewUlid(),
                    Type = "special",
                    Time = 120,
                },
            ],
        };

    private void EnableForeignKeys()
    {
        using MediaContext context = _media.CreateDbContext();
        context.Database.ExecuteSqlRaw("PRAGMA foreign_keys = ON;");
    }
}
