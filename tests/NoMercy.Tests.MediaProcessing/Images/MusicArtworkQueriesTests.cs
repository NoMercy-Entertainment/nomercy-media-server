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
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Music;
using NoMercy.Database.Queries.Images;
using NoMercy.Database.Queries.Music;
using NoMercy.Tests.Database.Queries;

namespace NoMercy.Tests.MediaProcessing.Images;

public sealed class MusicArtworkQueriesTests
{
    private const string CoverPath = "/cover.jpg";
    private const string CoverType = "cover";

    [Fact]
    public async Task Album_lookups_load_and_track_the_album()
    {
        Guid trackId = Guid.NewGuid();
        Album album = new()
        {
            Id = Guid.NewGuid(),
            Name = "Example Album",
            Cover = CoverPath,
        };
        ReleaseGroup group = new() { Id = Guid.NewGuid(), Title = "Example Release" };
        using InMemoryMedia media = new(
            album,
            group,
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
    [InlineData(true)]
    [InlineData(false)]
    public async Task Art_upsert_keeps_the_row_id_and_only_renames_album_art(bool artist)
    {
        Guid owner = Guid.NewGuid();
        Image original = Cover(owner, artist, "First name");
        using InMemoryMedia media = new(original);
        await using MediaContext context = media.CreateDbContext();
        Image incoming = Cover(owner, artist, "Updated name");
        incoming.Width = 800;

        if (artist)
            await ImageEdits.StoreArtistImagesAsync(context, [incoming]);
        else
            await ImageEdits.StoreReleaseImagesAsync(context, [incoming]);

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
