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
using NoMercy.Api.DTOs.Music;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Music;
using Xunit;

namespace NoMercy.Tests.Api.Dtos;

/// <summary>An album card reads the same whichever entity it was built from.</summary>
public class AlbumDtoTests
{
    private static Album MakeAlbum(Guid artistId, string? backgroundPath)
    {
        Artist artist = new() { Id = artistId, Name = "Artist" };
        if (backgroundPath is not null)
            artist.Images = [new() { Type = "background", FilePath = backgroundPath }];

        Album album = new()
        {
            Id = Guid.NewGuid(),
            Name = "Album",
            Description = "original bio",
            Cover = "/cover.jpg",
            Disambiguation = "deluxe",
            Year = 1999,
            Translations =
            [
                new() { Iso31661 = "NL", Description = "Nederlandse bio" },
                new() { Iso31661 = "DE", Description = "" },
            ],
        };
        album.AlbumArtist = [new(album.Id, artistId) { Album = album, Artist = artist }];
        return album;
    }

    [Fact]
    public void AlbumConstructor_WithTranslationForCountry_UsesTranslatedDescription()
    {
        AlbumDto dto = new(MakeAlbum(Guid.NewGuid(), null), "NL");

        dto.Description.Should().Be("Nederlandse bio");
    }

    [Fact]
    public void AlbumConstructor_WithEmptyTranslation_FallsBackToAlbumDescription()
    {
        AlbumDto dto = new(MakeAlbum(Guid.NewGuid(), null), "DE");

        dto.Description.Should().Be("original bio");
    }

    [Fact]
    public void AlbumConstructor_CopiesIdentityFields()
    {
        Album album = MakeAlbum(Guid.NewGuid(), "/bg.jpg");

        AlbumDto dto = new(album, "NL");

        (dto.Id, dto.Name, dto.Cover, dto.Disambiguation, dto.Year, dto.Type)
            .Should()
            .Be((album.Id, "Album", "/images/music/cover.jpg", "deluxe", 1999, "album"));
        dto.Link.ToString().Should().Be($"/music/albums/{album.Id}");
    }

    [Fact]
    public void AlbumConstructor_WithArtistBackground_BuildsBackdropFromTheArtistImage()
    {
        AlbumDto dto = new(MakeAlbum(Guid.NewGuid(), "/bg.jpg"), "NL");

        dto.Backdrop.Should().Be("/images/music/bg.jpg");
    }

    [Fact]
    public void AlbumConstructor_WithoutArtistBackground_LeavesBackdropEmpty()
    {
        AlbumDto dto = new(MakeAlbum(Guid.NewGuid(), null), "NL");

        dto.Backdrop.Should().BeNull();
    }

    [Fact]
    public void AlbumArtistConstructor_SetsTheArtistAndTheArtistBackdrop()
    {
        Guid artistId = Guid.NewGuid();
        Album album = MakeAlbum(artistId, "/bg.jpg");

        AlbumDto dto = new(album.AlbumArtist.Single(), "NL");

        (dto.AlbumArtist, dto.Backdrop).Should().Be((artistId, "/images/music/bg.jpg"));
    }

    [Fact]
    public void AlbumTrackConstructor_PicksTheHighestArtistIdAndTheAlbumImagesBackdrop()
    {
        Guid lowId = Guid.Parse("00000000-0000-4000-8000-000000000001");
        Guid highId = Guid.Parse("00000000-0000-4000-8000-000000000009");
        Album album = MakeAlbum(lowId, null);
        album.AlbumArtist.Add(new(album.Id, highId) { Album = album });
        album.Images = [new() { Type = "background", FilePath = "/album-bg.jpg" }];

        AlbumDto dto = new(new AlbumTrack { Album = album }, "NL");

        (dto.AlbumArtist, dto.Backdrop).Should().Be((highId, "/images/music/album-bg.jpg"));
    }
}
