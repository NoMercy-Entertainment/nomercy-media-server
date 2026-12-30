// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Music;
using NoMercy.Database.Models.Storage;
using NoMercy.Database.Queries.Music;

namespace NoMercy.Tests.Database.Queries;

public sealed class MusicScanEditsTests
{
    private const string Original = "Original";
    private const string Revised = "Revised";
    private const string Cover = "/cover.jpg";
    private readonly Library _library = new()
    {
        Id = Ulid.NewUlid(),
        Title = "Music",
        Type = "music",
    };
    private readonly Folder _folder = new()
    {
        Id = Ulid.NewUlid(),
        Path = "/music",
        DriverId = Driver.SystemLocalDriverId,
    };

    private InMemoryMedia Open() =>
        new(
            _library,
            _folder,
            new Driver
            {
                Id = Driver.SystemLocalDriverId,
                Name = "Sample",
                Type = "local",
            }
        );

    [Fact]
    public async Task Rescan_changes_group_title_but_keeps_cover()
    {
        using InMemoryMedia media = Open();
        await using MediaContext context = media.CreateDbContext();
        ReleaseGroup group = new()
        {
            Id = Guid.NewGuid(),
            LibraryId = _library.Id,
            Title = Original,
            Cover = Cover,
        };
        await MusicScanEdits.StoreGroupAsync(context, group);
        group.Title = Revised;
        group.Cover = null;
        await MusicScanEdits.StoreGroupAsync(context, group);
        ReleaseGroup stored = await context.ReleaseGroups.AsNoTracking().SingleAsync();
        stored.Title.Should().Be(Revised);
        stored.Cover.Should().Be(Cover);
    }

    [Fact]
    public async Task Rescan_changes_album_name_but_keeps_cover()
    {
        using InMemoryMedia media = Open();
        await using MediaContext context = media.CreateDbContext();
        Album album = new()
        {
            Id = Guid.NewGuid(),
            LibraryId = _library.Id,
            FolderId = _folder.Id,
            Name = Original,
            Cover = Cover,
            HostFolder = "/release",
        };
        await MusicScanEdits.StoreAlbumAsync(context, album);
        album.Name = Revised;
        album.Cover = null;
        await MusicScanEdits.StoreAlbumAsync(context, album);
        Album stored = await context.Albums.AsNoTracking().SingleAsync();
        stored.Name.Should().Be(Revised);
        stored.Cover.Should().Be(Cover);
        (await CoverRepairQueries.AlbumsAsync(context)).Should().Equal((album.Id, Cover));
        CoverRenameQueries.Albums(context).Single().Cover = Revised;
        await context.SaveChangesAsync();
        (await context.Albums.AsNoTracking().SingleAsync()).Cover.Should().Be(Revised);
    }

    [Fact]
    public async Task Rescan_takes_artist_sort_title_and_keeps_cover()
    {
        using InMemoryMedia media = Open();
        await using MediaContext context = media.CreateDbContext();
        Artist artist = new()
        {
            Id = Guid.NewGuid(),
            LibraryId = _library.Id,
            FolderId = _folder.Id,
            Name = Original,
            TitleSort = Original,
            HostFolder = "/artist",
            Cover = Cover,
        };
        await MusicScanEdits.StoreArtistAsync(context, artist);
        artist.TitleSort = Revised;
        artist.Cover = null;
        await MusicScanEdits.StoreArtistAsync(context, artist);
        Artist stored = await context.Artists.AsNoTracking().SingleAsync();
        stored.TitleSort.Should().Be(Revised);
        stored.Cover.Should().Be(Cover);
        (await CoverRepairQueries.ArtistsAsync(context)).Should().Equal((artist.Id, Cover));
        CoverRenameQueries.Artists(context).Single().Cover = Revised;
        await context.SaveChangesAsync();
        (await context.Artists.AsNoTracking().SingleAsync()).Cover.Should().Be(Revised);
    }

    [Fact]
    public async Task Rescan_takes_the_incoming_genre_name()
    {
        using InMemoryMedia media = new();
        await using MediaContext context = media.CreateDbContext();
        MusicGenre genre = new() { Id = Guid.NewGuid(), Name = Original };
        await MusicScanEdits.StoreGenreAsync(context, genre);
        genre.Name = Revised;
        await MusicScanEdits.StoreGenreAsync(context, genre);
        (await context.MusicGenres.AsNoTracking().SingleAsync()).Name.Should().Be(Revised);
    }

    [Theory]
    [InlineData(true, "first.flac")]
    [InlineData(false, "second.flac")]
    public async Task Track_rescan_keeps_missing_date_and_only_replaces_matched_files(
        bool keepPlacement,
        string expected
    )
    {
        using InMemoryMedia media = Open();
        await using MediaContext context = media.CreateDbContext();
        DateTime missing = new(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        Track track = new()
        {
            Id = Guid.NewGuid(),
            Name = Original,
            FolderId = _folder.Id,
            HostFolder = "/tracks",
            Filename = "first.flac",
            MissingSince = missing,
        };
        await MusicScanEdits.StoreTrackAsync(context, track, keepPlacement);
        track.MissingSince = null;
        track.Name = Revised;
        track.Filename = "second.flac";
        await MusicScanEdits.StoreTrackAsync(context, track, keepPlacement);
        Track stored = await context.Tracks.IgnoreQueryFilters().AsNoTracking().SingleAsync();
        stored.Name.Should().Be(Revised);
        stored.MissingSince.Should().Be(missing);
        stored.Filename.Should().Be(expected);
    }
}
