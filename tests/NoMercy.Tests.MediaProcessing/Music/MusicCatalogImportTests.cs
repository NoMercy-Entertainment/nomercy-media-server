// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using Microsoft.EntityFrameworkCore;
using NoMercy.Database;
using NoMercy.Database.Models.Music;
using NoMercy.Database.Queries.Music;
using NoMercy.MediaProcessing.MusicGenres;
using NoMercy.Tests.Database.Queries;

namespace NoMercy.Tests.MediaProcessing.Music;

public sealed class MusicCatalogImportTests
{
    private const string ArtistName = "Example artist";
    private const string AlbumName = "Example album";
    private const string ReleaseName = "Example release";
    private const string GenreName = "Example genre";

    [Fact]
    public async Task Catalog_refresh_updates_rows_at_the_same_provider_ids()
    {
        Artist artist = new()
        {
            Id = Guid.NewGuid(),
            Name = ArtistName,
            HostFolder = "/artist",
        };
        Album album = new() { Id = Guid.NewGuid(), Name = AlbumName };
        ReleaseGroup group = new() { Id = Guid.NewGuid(), Title = ReleaseName };
        using InMemoryMedia media = new();
        await using MediaContext context = media.CreateDbContext();

        await StoreCatalogAsync(context: context, artist: artist, album: album, group: group);
        artist.Description = "Artist description";
        album.Tracks = 7;
        group.Year = 2024;
        await StoreCatalogAsync(context: context, artist: artist, album: album, group: group);

        (await context.Artists.SingleAsync()).Description.Should().Be(artist.Description);
        (await context.Albums.SingleAsync()).Tracks.Should().Be(7);
        (await context.ReleaseGroups.SingleAsync()).Year.Should().Be(2024);
    }

    private static async Task StoreCatalogAsync(
        MediaContext context,
        Artist artist,
        Album album,
        ReleaseGroup group
    )
    {
        await MusicCatalogImportEdits.StoreArtistAsync(context, artist);
        await MusicCatalogImportEdits.StoreAlbumAsync(context, album);
        await MusicCatalogImportEdits.StoreReleaseGroupAsync(context, group);
    }

    [Fact]
    public async Task Genre_refresh_preserves_the_first_name_for_the_same_id()
    {
        Guid id = Guid.NewGuid();
        using InMemoryMedia media = new();
        await using MediaContext context = media.CreateDbContext();
        MusicGenreRepository repository = new(context);

        await repository.Store(new MusicGenre { Id = id, Name = GenreName });
        await repository.Store(new MusicGenre { Id = id, Name = "Revised genre" });

        MusicGenre stored = await context.MusicGenres.AsNoTracking().SingleAsync();
        stored.Id.Should().Be(id);
        stored.Name.Should().Be(GenreName);
    }

    [Fact]
    public async Task Artist_and_album_links_keep_one_row_per_pair()
    {
        Guid artist = Guid.NewGuid();
        Guid album = Guid.NewGuid();
        Guid group = Guid.NewGuid();
        Guid track = Guid.NewGuid();
        Ulid library = Ulid.NewUlid();
        using InMemoryMedia media = new();
        await using MediaContext context = media.CreateDbContext();

        for (int pass = 0; pass < 2; pass++)
        {
            await MusicCatalogImportEdits.StoreArtistLibraryAsync(context, new(artist, library));
            await MusicCatalogImportEdits.StoreAlbumLibraryAsync(context, new(album, library));
            await MusicCatalogImportEdits.StoreAlbumArtistAsync(context, new(album, artist));
            await MusicCatalogImportEdits.StoreArtistReleaseGroupAsync(context, new(artist, group));
            await MusicCatalogImportEdits.StoreAlbumReleaseGroupAsync(context, new(album, group));
            await MusicCatalogImportEdits.StoreArtistTrackAsync(context, new(artist, track));
        }

        (await context.ArtistLibrary.SingleAsync()).LibraryId.Should().Be(library);
        (await context.AlbumLibrary.SingleAsync()).AlbumId.Should().Be(album);
        (await context.AlbumArtist.SingleAsync()).ArtistId.Should().Be(artist);
        (await context.ArtistReleaseGroup.SingleAsync()).ReleaseGroupId.Should().Be(group);
        (await context.AlbumReleaseGroup.SingleAsync()).AlbumId.Should().Be(album);
        (await context.ArtistTrack.SingleAsync()).TrackId.Should().Be(track);
    }

    [Fact]
    public async Task A_genre_can_link_to_an_artist_album_release_and_track()
    {
        Guid genre = Guid.NewGuid();
        Guid artist = Guid.NewGuid();
        Guid album = Guid.NewGuid();
        Guid group = Guid.NewGuid();
        Guid track = Guid.NewGuid();
        using InMemoryMedia media = new();
        await using MediaContext context = media.CreateDbContext();

        await MusicCatalogImportEdits.StoreArtistGenresAsync(context, [new(artist, genre)]);
        await MusicCatalogImportEdits.StoreAlbumGenresAsync(context, [new(album, genre)]);
        await MusicCatalogImportEdits.StoreReleaseGroupGenreAsync(
            context,
            new() { GenreId = genre, ReleaseGroupId = group }
        );
        await MusicCatalogImportEdits.StoreTrackGenresAsync(context, [new(genre, track)]);

        (await context.ArtistMusicGenre.SingleAsync()).ArtistId.Should().Be(artist);
        (await context.AlbumMusicGenre.SingleAsync()).AlbumId.Should().Be(album);
        (await context.MusicGenreReleaseGroup.SingleAsync()).ReleaseGroupId.Should().Be(group);
        (await context.MusicGenreTrack.SingleAsync()).TrackId.Should().Be(track);
    }
}
