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
using NoMercy.Api.DTOs.Music;
using NoMercy.Api.Services.Music;
using NoMercy.Database.Models.Music;
using NoMercy.Database.Queries.Music;
using Xunit;

namespace NoMercy.Tests.Api.Services.Music;

[Trait("Category", "Unit")]
public class MusicPlaylistManagerFavoritesTests
{
    private static TrackUser Liked(Guid userId, string name) =>
        new()
        {
            UserId = userId,
            Track = new()
            {
                Id = Guid.NewGuid(),
                Name = name,
                Duration = "180",
                Filename = $"{name}.mp3",
                Folder = "/music/",
                FolderId = Ulid.NewUlid(),
            },
        };

    [Fact]
    public async Task GetPlaylist_Favorites_QueuesTheLikesOfTheCallerAfterTheStartedTrackByName()
    {
        Guid userId = Guid.NewGuid();
        TrackUser charlie = Liked(userId, "charlie");
        TrackUser alpha = Liked(userId, "alpha");
        TrackUser bravo = Liked(userId, "bravo");
        Mock<IMusicRepository> repository = new();
        repository
            .Setup(music => music.GetFavoriteTracks(userId, default))
            .ReturnsAsync([charlie, alpha, bravo]);

        (PlaylistTrackDto item, List<PlaylistTrackDto> playlist) = await new MusicPlaylistManager(
            repository.Object
        ).GetPlaylist(userId, MusicListTypes.Favorites, userId, bravo.Track.Id, "US");

        item.Id.Should().Be(bravo.Track.Id);
        item.Favorite.Should().BeTrue();
        playlist.Select(track => track.Name).Should().Equal("charlie", "alpha");
    }

    [Fact]
    public async Task GetPlaylist_Favorites_TrackTheCallerDoesNotLike_Throws()
    {
        Guid userId = Guid.NewGuid();
        Mock<IMusicRepository> repository = new();
        repository
            .Setup(music => music.GetFavoriteTracks(userId, default))
            .ReturnsAsync([Liked(userId, "alpha")]);

        Func<Task> start = () =>
            new MusicPlaylistManager(repository.Object).GetPlaylist(
                userId,
                MusicListTypes.Favorites,
                userId,
                Guid.NewGuid(),
                "US"
            );

        await start.Should().ThrowAsync<Exception>().WithMessage("Favorite track not found");
    }
}
