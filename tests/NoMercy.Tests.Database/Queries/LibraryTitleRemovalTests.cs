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
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Queries.Titles;

namespace NoMercy.Tests.Database.Queries;

public sealed class LibraryTitleRemovalTests
{
    private const int Target = 37;
    private const string Title = "Sample title";
    private readonly Library _library = new()
    {
        Id = Ulid.NewUlid(),
        Title = "Examples",
        Type = "movie",
    };

    [Fact]
    public async Task Removing_a_movie_returns_its_library_and_preserves_a_show_with_the_same_id()
    {
        Movie movie = new()
        {
            Id = Target,
            Title = Title,
            Library = _library,
        };
        using InMemoryMedia media = new(movie, Show());
        IReadOnlyList<RemovedTitle> removed = await LibraryTitleRemoval.MovieAsync(
            media,
            Target,
            CancellationToken.None
        );

        removed.Should().Equal(new RemovedTitle(Title, _library.Id));
        await using MediaContext context = media.CreateDbContext();
        (await context.Movies.AsNoTracking().AnyAsync()).Should().BeFalse();
        (await context.Tvs.AsNoTracking().SingleAsync()).Id.Should().Be(Target);
    }

    private Tv Show() =>
        new()
        {
            Id = Target,
            Title = Title,
            Library = _library,
        };

    [Fact]
    public async Task Removing_a_show_returns_its_title_before_deletion()
    {
        using InMemoryMedia media = new(Show());
        IReadOnlyList<RemovedTitle> removed = await LibraryTitleRemoval.ShowAsync(
            media,
            Target,
            CancellationToken.None
        );

        removed.Should().Equal(new RemovedTitle(Title, _library.Id));
        await using MediaContext context = media.CreateDbContext();
        (await context.Tvs.AsNoTracking().AnyAsync()).Should().BeFalse();
    }

    [Fact]
    public async Task Removing_a_collection_snapshots_both_library_links()
    {
        Library second = new()
        {
            Id = Ulid.NewUlid(),
            Title = "Archive",
            Type = _library.Type,
        };
        Collection group = new()
        {
            Id = Target,
            Title = Title,
            Library = _library,
        };
        using InMemoryMedia media = new(
            group,
            second,
            new CollectionLibrary(Target, _library.Id),
            new CollectionLibrary(Target, second.Id)
        );
        IReadOnlyList<RemovedTitle> removed = await LibraryTitleRemoval.CollectionAsync(
            media,
            Target,
            CancellationToken.None
        );

        removed
            .Should()
            .BeEquivalentTo(
                new[] { new RemovedTitle(Title, _library.Id), new RemovedTitle(Title, second.Id) }
            );
        await using MediaContext context = media.CreateDbContext();
        (await context.Collections.AsNoTracking().AnyAsync()).Should().BeFalse();
    }
}
