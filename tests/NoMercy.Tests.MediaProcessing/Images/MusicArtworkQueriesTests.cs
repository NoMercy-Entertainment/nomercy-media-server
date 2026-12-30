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
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Music;
using NoMercy.Database.Models.Storage;
using NoMercy.Database.Queries.Images;
using NoMercy.Database.Queries.Music;
using NoMercy.Tests.Database.Queries;

namespace NoMercy.Tests.MediaProcessing.Images;

public sealed class MusicArtworkQueriesTests
{
    private const string CoverPath = "/cover.jpg";
    private const string CoverType = "cover";
    private readonly Library _library = new()
    {
        Id = Ulid.NewUlid(),
        Title = "Records",
        Type = "music",
    };
    private readonly Folder _folder = new()
    {
        Id = Ulid.NewUlid(),
        Path = "/records",
        Driver = new Driver
        {
            Id = Driver.SystemLocalDriverId,
            Name = "Local",
            Type = "local",
        },
    };

    private Album Release(Guid id) =>
        new()
        {
            Id = id,
            Name = "Example Album",
            HostFolder = "/example",
            Cover = CoverPath,
            Library = _library,
            LibraryFolder = _folder,
        };

    private object Owner(Guid id, bool artist) =>
        artist switch
        {
            false => Release(id),
            true => new Artist
            {
                Id = id,
                Name = "Example Artist",
                HostFolder = "/artist",
                Library = _library,
                LibraryFolder = _folder,
            },
        };

    [Fact]
    public async Task Album_lookups_load_and_track_the_album()
    {
        Guid trackId = Guid.NewGuid();
        Album album = Release(Guid.NewGuid());
        ReleaseGroup group = new()
        {
            Id = Guid.NewGuid(),
            Title = "Example Release",
            Library = _library,
        };
        using InMemoryMedia media = new(
            album,
            group,
            new Track
            {
                Id = trackId,
                Name = "Example Track",
                LibraryFolder = _folder,
            },
            new AlbumTrack(album.Id, trackId),
            new AlbumReleaseGroup(album.Id, group.Id)
        );
        await using MediaContext context = media.CreateDbContext();

        Album? trackAlbum = await MusicArtworkQueries.FindTrackAlbumAsync(
            context,
            trackId,
            CancellationToken.None
        );
        ReleaseGroup release = await MusicArtworkQueries.FindReleaseGroupWithAlbumsAsync(
            context,
            group.Id
        );

        Assert.NotNull(trackAlbum);
        trackAlbum.Cover.Should().Be(CoverPath);
        release.AlbumReleaseGroup.Single().Album.Should().BeSameAs(trackAlbum);
        context.Entry(trackAlbum).State.Should().Be(EntityState.Unchanged);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task Art_upsert_keeps_the_row_id_and_only_renames_album_art(
        bool artist,
        bool returning
    )
    {
        Guid owner = Guid.NewGuid();
        Image original = Cover(owner, artist, "First name");
        using InMemoryMedia media = new(Owner(owner, artist), original);
        await using MediaContext context = media.CreateDbContext();
        Image incoming = Cover(owner, artist, "Updated name");
        incoming.Width = 800;

        await SaveAsync(context, incoming, artist: artist, returning: returning);

        Image row = await context.Images.AsNoTracking().SingleAsync();
        row.Id.Should().Be(original.Id);
        row.Width.Should().Be(800);
        row.Name.Should()
            .Be(
                artist switch
                {
                    true => original.Name,
                    false => incoming.Name,
                }
            );
    }

    private static async Task SaveAsync(
        MediaContext context,
        Image incoming,
        bool artist,
        bool returning
    )
    {
        if (!returning && artist)
            await ImageEdits.UpsertArtistImagesAsync(context, [incoming]);
        else if (!returning)
            await ImageEdits.UpsertReleaseImagesAsync(context, [incoming]);
        else if (artist)
            await ImageEdits.StoreArtistImagesAsync(context, [incoming]);
        else
            await ImageEdits.StoreReleaseImagesAsync(context, [incoming]);
    }

    private static Image Cover(Guid owner, bool artist, string name)
    {
        Image cover = new()
        {
            FilePath = CoverPath,
            Type = CoverType,
            Name = name,
        };
        if (artist)
            cover.ArtistId = owner;
        else
            cover.AlbumId = owner;
        return cover;
    }
}
