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

using Moq;
using NoMercy.Data.Services;
using NoMercy.Database;
using NoMercy.Database.Queries.Music;
using NoMercy.Database.Queries.Shared;
using NoMercy.NmSystem.Information;
using NoMercy.Storage;
using NoMercy.Tests.Database.Queries;
using Xunit;

namespace NoMercy.Tests.Api.Music;

// The genre cover pick asks the artwork store it is built with whether a cover file is
// there; it never reaches for a store set somewhere else in the process.
[Trait("Category", "Unit")]
public class MusicGenreCoverStorageTests
{
    private static readonly PaletteColors Palette = new()
    {
        Primary = "#336699",
        DarkVibrant = "#336699",
    };

    [Fact]
    public async Task GetMusicGenreCoversAsync_WithoutAStoreSetAtStartup_AnswersTheCoversItsStoreHolds()
    {
        Guid userId = Guid.NewGuid();
        Guid genreId = Guid.NewGuid();
        using InMemoryMedia media = MusicGenreSeed.Genre(
            userId,
            genreId,
            "rock",
            Palette,
            "/held.jpg",
            "/elsewhere.jpg"
        );
        Mock<IStorage> store = new();
        store
            .Setup(s =>
                s.ExistsAsync(
                    Path.Combine(AppFiles.MusicImagesPath, "held.jpg"),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(true);
        MusicGenreCards cards = new(
            new(media),
            media,
            new MusicCoverPresence(store.Object).IsStoredAsync
        );

        GroupPoster[] covers = await cards.GetMusicGenreCoversAsync(userId, genreId);

        covers.Select(cover => cover.Src).Should().Equal("/held.jpg");
    }
}
