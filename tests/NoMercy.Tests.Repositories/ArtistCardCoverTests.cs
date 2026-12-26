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
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Music;
using NoMercy.Database.Models.Storage;
using NoMercy.Database.Models.Users;
using NoMercy.Database.Queries.Music;
using NoMercy.Tests.Repositories.Infrastructure;

namespace NoMercy.Tests.Repositories;

/// <summary>An artist without a cover shows an own photo, else an album cover, on every card list.</summary>
[Trait("Category", "Unit")]
public class ArtistCardCoverTests : IDisposable
{
    private const string CompilationCover = "/a-compilation.jpg";
    private const string OwnAlbumCover = "/own-album.jpg";

    // The five lists of the old routes and the three of the new pages.
    private const int EveryList = 8;

    private readonly IDbContextFactory<MediaContext> _factory;
    private readonly MediaContext _context;
    private readonly SqliteConnection _connection;
    private readonly MusicRepository _repository;
    private readonly Guid _artistId = Guid.NewGuid();
    private readonly Artist _artist;

    public ArtistCardCoverTests()
    {
        (_factory, _connection) = TestMediaContextFactory.CreateFactory();
        _context = _factory.CreateDbContext();
        _repository = new(_factory, _ => Task.FromResult(false));
        _artist = Seed();
    }

    private Artist Seed()
    {
        _context.Users.Add(
            new()
            {
                Id = SeedConstants.UserId,
                Email = "listener@example.test",
                Name = "Test Listener",
                Owner = true,
                Allowed = true,
                Manage = true,
            }
        );
        if (!_context.Drivers.Any(driver => driver.Id == Driver.SystemLocalDriverId))
            _context.Drivers.Add(
                new()
                {
                    Id = Driver.SystemLocalDriverId,
                    Name = "Local Filesystem",
                    Type = "local",
                    Config = """{"rootPath":"/"}""",
                    CreatedAt = DateTimeOffset.UtcNow,
                    UpdatedAt = DateTimeOffset.UtcNow,
                }
            );
        Library library = NewLibrary("Music");
        Library otherLibrary = NewLibrary("Someone else's music");
        Folder folder = new()
        {
            Id = Ulid.NewUlid(),
            Path = "/media/music",
            DriverId = Driver.SystemLocalDriverId,
        };
        _context.Libraries.AddRange(library, otherLibrary);
        _context.Folders.Add(folder);
        _context.SaveChanges();
        _context.LibraryUser.Add(new(library.Id, SeedConstants.UserId));

        Artist artist = new()
        {
            Id = _artistId,
            Name = "Alpha Artist",
            LibraryId = library.Id,
            FolderId = folder.Id,
            HostFolder = "/media/music/alpha",
            Library = library,
            LibraryFolder = folder,
        };
        _context.Artists.Add(artist);
        _context.ArtistUser.Add(new(_artistId, SeedConstants.UserId));

        AddAlbum(CompilationCover, library, folder);
        AddAlbum("/0-hidden-library.jpg", otherLibrary, folder);
        Guid ownAlbum = AddAlbum(OwnAlbumCover, library, folder);
        _context.AlbumArtist.Add(new(ownAlbum, _artistId));
        _context.SaveChanges();
        return artist;
    }

    private static Library NewLibrary(string title) =>
        new()
        {
            Id = Ulid.NewUlid(),
            Title = title,
            Type = "music",
            Order = 3,
        };

    private Guid AddAlbum(string cover, Library library, Folder folder)
    {
        Album album = new()
        {
            Id = Guid.NewGuid(),
            Name = cover,
            Cover = cover,
            LibraryId = library.Id,
            FolderId = folder.Id,
            HostFolder = $"/media/music{cover}",
            Year = 2020,
            Library = library,
            LibraryFolder = folder,
        };
        Track track = new()
        {
            Id = Guid.NewGuid(),
            Name = $"Track on {cover}",
            TrackNumber = 1,
            DiscNumber = 1,
            Duration = "00:03:00",
            FolderId = folder.Id,
            LibraryFolder = folder,
        };
        _context.Albums.Add(album);
        _context.Tracks.Add(track);
        _context.AlbumTrack.Add(new(album.Id, track.Id));
        _context.ArtistTrack.Add(new(_artistId, track.Id));
        return album.Id;
    }

    private void AddImage(string type, string path)
    {
        _context.Images.Add(
            new()
            {
                ArtistId = _artistId,
                Type = type,
                FilePath = path,
            }
        );
        _context.SaveChanges();
    }

    private async Task<string?[]> CoversOnEveryList()
    {
        MusicStartPageData start = await _repository.GetMusicStartPageAsync(SeedConstants.UserId);
        List<ArtistCardDto>[] lists =
        [
            await _repository.GetArtistCardsAsync(SeedConstants.UserId, "a"),
            await _repository.GetAllArtistCardsAsync(SeedConstants.UserId),
            await _repository.GetFavoriteArtistCardsAsync(SeedConstants.UserId),
            await _repository.GetArtistCardsByIdsAsync([_artistId], SeedConstants.UserId),
            start.FavoriteArtists,
        ];
        List<MusicCardRow>[] pages =
        [
            await new MusicLetterQueries(_factory).Artists(SeedConstants.UserId, "a", default),
            await new MusicQueries(_factory).FavoriteArtists(SeedConstants.UserId, 36, default),
            await new MusicSearchQueries(_factory).Artists(SeedConstants.UserId, "alpha", default),
        ];

        return
        [
            .. lists.Select(list => list.Single().Cover),
            .. pages.Select(page => page.Single().Cover),
        ];
    }

    [Fact]
    public async Task Without_a_photo_the_card_shows_the_artists_own_album_from_the_same_library()
    {
        (await CoversOnEveryList()).Should().Equal(Enumerable.Repeat(OwnAlbumCover, EveryList));
    }

    [Fact]
    public async Task An_own_photo_goes_before_an_album_cover()
    {
        AddImage("hdLogo", "/0-logo.png");
        AddImage("background", "/photo.jpg");

        (await CoversOnEveryList()).Should().Equal(Enumerable.Repeat("/photo.jpg", EveryList));
    }

    [Fact]
    public async Task A_portrait_goes_before_a_wide_photo()
    {
        AddImage("background", "/a-wide-photo.jpg");
        AddImage("thumb", "/portrait.jpg");

        (await CoversOnEveryList()).Should().Equal(Enumerable.Repeat("/portrait.jpg", EveryList));
    }

    [Fact]
    public async Task The_artists_own_cover_stays()
    {
        _artist.Cover = "/cover.jpg";
        AddImage("thumb", "/portrait.jpg");

        (await CoversOnEveryList()).Should().Equal(Enumerable.Repeat("/cover.jpg", EveryList));
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
        GC.SuppressFinalize(this);
    }
}
