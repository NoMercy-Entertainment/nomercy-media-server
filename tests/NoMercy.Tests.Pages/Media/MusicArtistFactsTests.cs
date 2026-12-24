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

/// <summary>What the desktop page of an artist shows beside the tracks.</summary>
[Trait("Category", "Music")]
public class MusicArtistFactsTests
{
    private static readonly MusicDetailQueries Queries = new(MusicDetailDatabases.Music);

    [Fact]
    public async Task Banner_IsTheBannerWithTheMostVotes_BeforeAnyBackground()
    {
        string? banner = await Queries.ArtistBanner(
            MusicDetailDatabases.MainArtist,
            CancellationToken.None
        );

        banner.Should().Be("/aria-wide.jpg");
    }

    [Fact]
    public async Task Banner_OfAnArtistWithoutPictures_IsNothing()
    {
        string? banner = await Queries.ArtistBanner(
            MusicDetailDatabases.OtherArtist,
            CancellationToken.None
        );

        banner.Should().BeNull();
    }

    [Fact]
    public async Task Genres_ComeByName()
    {
        List<MusicRef> genres = await Queries.ArtistGenres(
            MusicDetailDatabases.MainArtist,
            CancellationToken.None
        );

        genres
            .Select(Facts)
            .Should()
            .Equal(
                (MusicDetailDatabases.Blues, "blues", null),
                (MusicDetailDatabases.Rock, "rock", null)
            );
    }

    [Fact]
    public async Task Guests_AreTheOtherArtistsOnTheTracks_WithTheirPicture()
    {
        List<MusicRef> guests = await GuestsOf(MusicDetailDatabases.MainArtist);

        guests
            .Select(Facts)
            .Should()
            .Equal((MusicDetailDatabases.OtherArtist, "Bo Vale", "/bo.jpg"));
    }

    // SQLite writes an id in capitals, C# in small letters: the id itself is what counts.
    private static (Guid Id, string Name, string? Cover) Facts(MusicRef one) =>
        (Guid.Parse(one.Id), one.Name, one.Cover);

    [Fact]
    public async Task Guests_WithoutAPicture_StayOut()
    {
        List<MusicRef> guests = await GuestsOf(MusicDetailDatabases.OtherArtist);

        guests.Should().BeEmpty();
    }

    private static async Task<List<MusicRef>> GuestsOf(Guid artist)
    {
        List<MusicTrackLine> lines = await Queries.ArtistTracks(
            BudgetDatabase.Caller,
            artist,
            CancellationToken.None
        );

        return await Queries.Guests(artist, lines, CancellationToken.None);
    }
}
