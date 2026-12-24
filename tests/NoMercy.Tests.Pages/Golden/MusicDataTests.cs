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

using NoMercy.Pages.Media.Music;
using NoMercy.Rune;
using NoMercy.Tests.Database.Queries.Budget;
using NoMercy.Tests.Pages.Media;
using Xunit;

namespace NoMercy.Tests.Pages.Golden;

/// <summary>Every music page answers its whole page from the seeded music databases. The seed ids are named in the golden.</summary>
[Collection(SeededTests.Name)]
[Trait("Category", "Unit")]
public sealed class MusicDataTests
{
    private static readonly BudgetDatabase Detail = MusicDetailDatabases.Music;
    private static readonly Type[] Seed = [typeof(MusicDetailDatabases)];

    internal static readonly GoldenCase[] Cases =
    [
        GoldenPages.Of<MusicStartPageController>("music", GridPageDatabases.Music),
        GoldenPages.Of<MusicStartPageController>("music", GridPageDatabases.Music, Screen.Tv),
        GoldenPages.Of<AlbumPageController>(
            "music",
            Detail,
            seedTypes: Seed,
            arguments: ("id", MusicDetailDatabases.Sunrise.ToString())
        ),
        GoldenPages.Of<AlbumPageController>(
            "music",
            Detail,
            Screen.Tv,
            seedTypes: Seed,
            arguments: ("id", MusicDetailDatabases.Sunrise.ToString())
        ),
        GoldenPages.Of<ArtistPageController>(
            "music",
            Detail,
            seedTypes: Seed,
            arguments: ("id", MusicDetailDatabases.MainArtist.ToString())
        ),
        GoldenPages.Of<ArtistPageController>(
            "music",
            Detail,
            Screen.Phone,
            seedTypes: Seed,
            arguments: ("id", MusicDetailDatabases.MainArtist.ToString())
        ),
        GoldenPages.Of<PlaylistPageController>(
            "music",
            Detail,
            seedTypes: Seed,
            arguments: ("id", MusicDetailDatabases.RoadMix.ToString())
        ),
        GoldenPages.Of<LikedTracksPageController>("music", Detail, seedTypes: Seed),
        GoldenPages.Of<NoMercy.Pages.Media.Music.GenrePageController>(
            "music",
            Detail,
            seedTypes: Seed,
            arguments: ("id", MusicDetailDatabases.Rock.ToString())
        ),
        GoldenPages.Of<NoMercy.Pages.Media.Music.GenresPageController>(
            "music",
            Detail,
            seedTypes: Seed
        ),
        GoldenPages.Of<GenresLetterPageController>(
            "music",
            Detail,
            seedTypes: Seed,
            arguments: ("letter", "R")
        ),
        GoldenPages.Of<ArtistsLetterPageController>(
            "music",
            Detail,
            seedTypes: Seed,
            arguments: ("letter", "A")
        ),
        GoldenPages.Of<AlbumsLetterPageController>(
            "music",
            Detail,
            seedTypes: Seed,
            arguments: ("letter", "S")
        ),
        GoldenPages.Of<PlaylistsPageController>("music", Detail, seedTypes: Seed),
    ];

    public static TheoryData<string> Names() => [.. Cases.Select(golden => golden.Name)];

    [Theory]
    [MemberData(nameof(Names))]
    public async Task The_music_page_answers_its_golden(string name) =>
        await GoldenAssert.Answers(Cases.Single(golden => golden.Name == name));
}
