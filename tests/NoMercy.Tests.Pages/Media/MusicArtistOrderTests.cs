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

using NoMercy.Database.Queries.Music;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>The artists of a track come in the order they were stored, as today's pages show them.</summary>
[Trait("Category", "Music")]
public class MusicArtistOrderTests
{
    private static readonly BudgetDatabase Database = new(
        movies: 0,
        shows: 0,
        extra: MusicDetailDatabases.SeedDuet
    );

    [Fact]
    public async Task ATrackLine_NamesTheArtistsAsStored()
    {
        List<MusicTrackLine> lines = await new MusicDetailQueries(Database).ArtistTracks(
            BudgetDatabase.Caller,
            MusicDetailDatabases.MainArtist,
            CancellationToken.None
        );

        lines
            .Single()
            .Artists.Select(artist => artist.Name)
            .Should()
            .Equal("Zoe Last", "Abe Early");
    }

    [Fact]
    public async Task ATrackFoundBySearch_NamesTheArtistStoredFirst()
    {
        List<MusicTrackRow> found = await new MusicSearchQueries(Database).Tracks(
            BudgetDatabase.Caller,
            "duet",
            CancellationToken.None
        );

        found.Single().Artist.Should().Be("Zoe Last");
    }
}
