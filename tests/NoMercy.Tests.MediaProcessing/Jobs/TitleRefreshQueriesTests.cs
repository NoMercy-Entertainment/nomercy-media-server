// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using NoMercy.Database;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.People;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Queries.Imports;
using NoMercy.Tests.Database.Queries;

namespace NoMercy.Tests.MediaProcessing.Jobs;

public sealed class TitleRefreshQueriesTests
{
    private const int ShowId = 42;
    private const int MovieId = 53;
    private const int PersonId = 64;

    [Fact]
    public async Task Change_matching_keeps_links_for_movies_and_the_current_library_for_shows()
    {
        Ulid library = Ulid.NewUlid();
        using InMemoryMedia media = new(
            new Movie { Id = MovieId, Title = "Example movie" },
            new LibraryMovie(library, MovieId),
            new Tv
            {
                Id = ShowId,
                LibraryId = library,
                Title = "Example show",
            },
            new Tv
            {
                Id = ShowId + 1,
                LibraryId = Ulid.Empty,
                Title = "Unfiled show",
            },
            new Person { Id = PersonId, Name = "Example person" }
        );
        await using MediaContext context = media.CreateDbContext();
        CancellationToken ct = CancellationToken.None;

        (await TitleRefreshQueries.ChangedMovieLinksAsync(context, [MovieId, 99], ct))
            .Single()
            .LibraryId.Should()
            .Be(library);
        (await TitleRefreshQueries.ChangedShowsAsync(context, [ShowId, ShowId + 1], ct))
            .Should()
            .Equal((ShowId, library));
        (await TitleRefreshQueries.ChangedPeopleAsync(context, [PersonId, 99], ct))
            .Should()
            .Equal(PersonId);
    }
}
