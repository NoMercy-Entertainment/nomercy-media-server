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

using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Storage;
using NoMercy.Database.Models.Users;
using NoMercy.Database.Queries.Music;
using NoMercy.NmSystem.Extensions;
using NoMercy.Tests.Repositories.Infrastructure;

namespace NoMercy.Tests.Repositories;

[Trait("Category", "Unit")]
public class MusicSearchDbFilterTests : IDisposable
{
    private readonly string _dbName = Guid.NewGuid().ToString();
    private readonly SqliteConnection _keepAliveConnection;

    public MusicSearchDbFilterTests()
    {
        _keepAliveConnection = new($"DataSource={_dbName};Mode=Memory;Cache=Shared");
        _keepAliveConnection.Open();
        _keepAliveConnection.CreateFunction("normalize_search", (string? input) =>
            input?.NormalizeSearch() ?? string.Empty
        );

        using MediaContext seedContext = CreateContext();
        seedContext.Database.EnsureCreated();
        SeedSearchData(seedContext);
    }

    private MediaContext CreateContext()
    {
        SqliteConnection connection = new($"DataSource={_dbName};Mode=Memory;Cache=Shared");
        connection.Open();
        connection.CreateFunction("normalize_search", (string? input) =>
            input?.NormalizeSearch() ?? string.Empty
        );

        DbContextOptions<MediaContext> options = new DbContextOptionsBuilder<MediaContext>()
            .UseSqlite(connection, o =>
                o.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery)
            )
            .AddInterceptors(new SqliteNormalizeSearchInterceptor())
            .Options;

        return new TestMediaContext(options);
    }

    private IDbContextFactory<MediaContext> CreateFactory()
    {
        DbContextOptions<MediaContext> options = new DbContextOptionsBuilder<MediaContext>()
            .UseSqlite($"DataSource={_dbName};Mode=Memory;Cache=Shared", o =>
                o.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery)
            )
            .AddInterceptors(new SqliteNormalizeSearchInterceptor())
            .Options;
        return new TestDbContextFactory(options);
    }

    private static void SeedSearchData(MediaContext context)
    {
        User user = new()
        {
            Id = SeedConstants.UserId,
            Email = "test@nomercy.tv",
            Name = "Test User",
            Owner = true,
            Allowed = true,
            Manage = true,
        };
        context.Users.Add(user);

        Library library = new()
        {
            Id = SeedConstants.MovieLibraryId,
            Title = "Music",
            Type = "music",
            Order = 1,
        };
        context.Libraries.Add(library);
        context.LibraryUser.Add(new(SeedConstants.MovieLibraryId, SeedConstants.UserId));

        Driver systemLocalDriver = new()
        {
            Id = Driver.SystemLocalDriverId,
            Name = "Local Filesystem",
            Type = "local",
            Config = """{"rootPath":"/"}""",
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow,
        };
        context.Drivers.Add(systemLocalDriver);

        Folder folder = new()
        {
            Id = SeedConstants.MovieFolderId,
            Path = "/media/music",
            DriverId = Driver.SystemLocalDriverId,
        };
        context.Folders.Add(folder);

        // Add all entities in one batch to avoid tracking conflicts
        // (the `= new()` defaults on navigation properties are resolved when parent is in same batch)
        context.Artists.Add(
            new()
            {
                Id = Guid.Parse("a0000001-0000-0000-0000-000000000001"),
                Name = "Beyoncé",
                TitleSort = "beyonce",
                Cover = "/test.jpg",
                HostFolder = "/media/music/Beyonce",
                LibraryId = SeedConstants.MovieLibraryId,
                FolderId = SeedConstants.MovieFolderId,
            }
        );
        context.Artists.Add(
            new()
            {
                Id = Guid.Parse("a0000001-0000-0000-0000-000000000002"),
                Name = "Mötley Crüe",
                TitleSort = "motley crue",
                Cover = "/test.jpg",
                HostFolder = "/media/music/Motley Crue",
                LibraryId = SeedConstants.MovieLibraryId,
                FolderId = SeedConstants.MovieFolderId,
            }
        );
        context.Artists.Add(
            new()
            {
                Id = Guid.Parse("a0000001-0000-0000-0000-000000000003"),
                Name = "AC/DC",
                TitleSort = "acdc",
                Cover = "/test.jpg",
                HostFolder = "/media/music/ACDC",
                LibraryId = SeedConstants.MovieLibraryId,
                FolderId = SeedConstants.MovieFolderId,
            }
        );
        context.Artists.Add(
            new()
            {
                Id = Guid.Parse("a0000001-0000-0000-0000-000000000004"),
                Name = "Twenty—One Pilots",
                TitleSort = "twenty one pilots",
                Cover = "/test.jpg",
                HostFolder = "/media/music/Twenty One Pilots",
                LibraryId = SeedConstants.MovieLibraryId,
                FolderId = SeedConstants.MovieFolderId,
            }
        );
        context.Artists.Add(
            new()
            {
                Id = Guid.Parse("a0000001-0000-0000-0000-000000000005"),
                Name = "The Rolling Stones",
                TitleSort = "rolling stones",
                Cover = "/test.jpg",
                HostFolder = "/media/music/The Rolling Stones",
                LibraryId = SeedConstants.MovieLibraryId,
                FolderId = SeedConstants.MovieFolderId,
            }
        );

        context.Albums.Add(
            new()
            {
                Id = Guid.Parse("b0000001-0000-0000-0000-000000000001"),
                Name = "Résumé",
                Cover = "/test.jpg",
                HostFolder = "/media/music/Resume",
                Library = library,
                LibraryFolder = folder,
            }
        );
        context.Albums.Add(
            new()
            {
                Id = Guid.Parse("b0000001-0000-0000-0000-000000000002"),
                Name = "Greatest Hits",
                Cover = "/test.jpg",
                HostFolder = "/media/music/Greatest Hits",
                Library = library,
                LibraryFolder = folder,
            }
        );

        context.SaveChanges();

        // Second batch: Tracks and Playlists (after Library/Folder are committed)
        context.Tracks.Add(
            new()
            {
                Id = Guid.Parse("c0000001-0000-0000-0000-000000000001"),
                Name = "Déjà Vu",
                Filename = "deja_vu.mp3",
                Duration = "3:45",
                Quality = 320,
                Folder = "/media/music/Deja Vu",
                HostFolder = "/media/music/Deja Vu",
                FolderId = SeedConstants.MovieFolderId,
            }
        );
        context.Tracks.Add(
            new()
            {
                Id = Guid.Parse("c0000001-0000-0000-0000-000000000002"),
                Name = "Rock You Like a Hurricane",
                Filename = "rock_you.mp3",
                Duration = "4:10",
                Quality = 320,
                Folder = "/media/music/Rock",
                HostFolder = "/media/music/Rock",
                FolderId = SeedConstants.MovieFolderId,
            }
        );

        context.Playlists.Add(
            new()
            {
                Id = Guid.Parse("d0000001-0000-0000-0000-000000000001"),
                Name = "Café Vibes",
                UserId = SeedConstants.UserId,
            }
        );
        context.Playlists.Add(
            new()
            {
                Id = Guid.Parse("d0000001-0000-0000-0000-000000000002"),
                Name = "Road Trip",
                UserId = SeedConstants.UserId,
            }
        );

        context.SaveChanges();

        // Search only returns artists and albums that have a playable track.
        Guid playableTrackId = Guid.Parse("c0000001-0000-0000-0000-000000000001");
        context.LibraryTrack.Add(new(SeedConstants.MovieLibraryId, playableTrackId));
        for (int number = 1; number <= 5; number++)
        {
            context.ArtistTrack.Add(
                new(Guid.Parse($"a0000001-0000-0000-0000-00000000000{number}"), playableTrackId)
            );
        }
        for (int number = 1; number <= 2; number++)
        {
            context.AlbumTrack.Add(
                new(Guid.Parse($"b0000001-0000-0000-0000-00000000000{number}"), playableTrackId)
            );
        }
        context.SaveChanges();
    }

    [Fact]
    public async Task SearchArtistIdsAsync_AccentedQuery_FindsMatch()
    {
        MusicRepository repository = new(CreateFactory(), _ => Task.FromResult(false));

        // "beyonce" should find "Beyoncé" via accent normalization
        List<Guid> ids = await repository.SearchArtistIdsAsync("beyonce", SeedConstants.UserId);
        Assert.Single(ids);
        Assert.Equal(Guid.Parse("a0000001-0000-0000-0000-000000000001"), ids[0]);
    }

    [Fact]
    public async Task SearchArtistIdsAsync_UmlautQuery_FindsMatch()
    {
        MusicRepository repository = new(CreateFactory(), _ => Task.FromResult(false));

        // "motley crue" should find "Mötley Crüe"
        List<Guid> ids = await repository.SearchArtistIdsAsync("motley crue", SeedConstants.UserId);
        Assert.Single(ids);
        Assert.Equal(Guid.Parse("a0000001-0000-0000-0000-000000000002"), ids[0]);
    }

    [Fact]
    public async Task SearchArtistIdsAsync_EmDashNormalized_FindsMatch()
    {
        MusicRepository repository = new(CreateFactory(), _ => Task.FromResult(false));

        // "twenty-one" should find "Twenty—One Pilots" (em dash normalized to hyphen)
        List<Guid> ids = await repository.SearchArtistIdsAsync("twenty-one", SeedConstants.UserId);
        Assert.Single(ids);
        Assert.Equal(Guid.Parse("a0000001-0000-0000-0000-000000000004"), ids[0]);
    }

    [Fact]
    public async Task SearchArtistIdsAsync_CaseInsensitive_FindsMatch()
    {
        MusicRepository repository = new(CreateFactory(), _ => Task.FromResult(false));

        // "rolling stones" should find "The Rolling Stones"
        List<Guid> ids = await repository.SearchArtistIdsAsync(
            "rolling stones",
            SeedConstants.UserId
        );
        Assert.Single(ids);
        Assert.Equal(Guid.Parse("a0000001-0000-0000-0000-000000000005"), ids[0]);
    }

    [Fact]
    public async Task SearchArtistIdsAsync_NoMatch_ReturnsEmpty()
    {
        MusicRepository repository = new(CreateFactory(), _ => Task.FromResult(false));

        List<Guid> ids = await repository.SearchArtistIdsAsync(
            "nonexistent artist",
            SeedConstants.UserId
        );
        Assert.Empty(ids);
    }

    [Fact]
    public async Task SearchAlbumIdsAsync_AccentedAlbum_FindsMatch()
    {
        MusicRepository repository = new(CreateFactory(), _ => Task.FromResult(false));

        // "resume" should find "Résumé"
        List<Guid> ids = await repository.SearchAlbumIdsAsync("resume", SeedConstants.UserId);
        Assert.Single(ids);
        Assert.Equal(Guid.Parse("b0000001-0000-0000-0000-000000000001"), ids[0]);
    }

    [Fact]
    public async Task SearchTrackIdsAsync_AccentedTrack_FindsMatch()
    {
        MusicRepository repository = new(CreateFactory(), _ => Task.FromResult(false));

        // "deja vu" should find "Déjà Vu"
        List<Guid> ids = await repository.SearchTrackIdsAsync("deja vu", SeedConstants.UserId);
        Assert.Single(ids);
        Assert.Equal(Guid.Parse("c0000001-0000-0000-0000-000000000001"), ids[0]);
    }

    [Fact]
    public async Task SearchPlaylistIdsAsync_AccentedPlaylist_FindsMatch()
    {
        MusicRepository repository = new(CreateFactory(), _ => Task.FromResult(false));

        // "cafe" should find "Café Vibes"
        List<Guid> ids = await repository.SearchPlaylistIdsAsync("cafe", SeedConstants.UserId);
        Assert.Single(ids);
        Assert.Equal(Guid.Parse("d0000001-0000-0000-0000-000000000001"), ids[0]);
    }

    [Fact]
    public async Task SearchArtistIdsAsync_QueryIsDbSide_NotFullTableScan()
    {
        // Verify the query has a WHERE clause containing normalize_search
        string dbName = Guid.NewGuid().ToString();
        await using SqliteConnection connection = new(
            $"DataSource={dbName};Mode=Memory;Cache=Shared"
        );
        connection.Open();
        connection.CreateFunction("normalize_search", (string? input) =>
            input?.NormalizeSearch() ?? string.Empty
        );

        SqlCaptureInterceptor interceptor = new();
        DbContextOptions<MediaContext> options = new DbContextOptionsBuilder<MediaContext>()
            .UseSqlite($"DataSource={dbName};Mode=Memory;Cache=Shared", o =>
                o.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery)
            )
            .AddInterceptors([
                interceptor,
                new SqliteNormalizeSearchInterceptor(),
            ])
            .Options;

        using (TestMediaContext initContext = new(options))
        {
            await initContext.Database.EnsureCreatedAsync();
        }

        MusicRepository repository = new(new TestDbContextFactory(options), _ =>
            Task.FromResult(false)
        );
        interceptor.Clear();

        await repository.SearchArtistIdsAsync("test", SeedConstants.UserId);

        // Verify SQL contains normalize_search function call in WHERE clause
        string capturedSql = string.Join(" ", interceptor.CapturedSql);
        Assert.Contains("normalize_search", capturedSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("WHERE", capturedSql, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SearchArtistIdsAsync_PartialMatch_FindsMultiple()
    {
        MusicRepository repository = new(CreateFactory(), _ => Task.FromResult(false));

        // "e" should match multiple artists (Beyoncé, Mötley Crüe, Twenty—One Pilots, The Rolling Stones)
        List<Guid> ids = await repository.SearchArtistIdsAsync("e", SeedConstants.UserId);
        Assert.True(ids.Count > 1, "Partial match 'e' should match multiple artists");
    }

    // AUD-1229: search lists only the user's own playlists and accessible libraries.
    [Theory]
    [InlineData("playlist-ids")]
    [InlineData("playlist-cards")]
    [InlineData("album-ids")]
    [InlineData("album-cards")]
    [InlineData("artist-ids")]
    [InlineData("artist-cards")]
    [InlineData("track-ids")]
    [InlineData("track-cards")]
    public async Task Search_ReturnsNothingOutsideTheUsersPlaylistsAndLibraries(string kind)
    {
        MusicRepository repository = new(CreateFactory(), _ => Task.FromResult(false));
        Guid otherUser = SeedConstants.OtherUserId;
        Guid playlistId = Guid.Parse("d0000001-0000-0000-0000-000000000001");
        Guid albumId = Guid.Parse("b0000001-0000-0000-0000-000000000001");
        Guid artistId = Guid.Parse("a0000001-0000-0000-0000-000000000001");
        Guid trackId = Guid.Parse("c0000001-0000-0000-0000-000000000001");

        int found = kind switch
        {
            "playlist-ids" => (await repository.SearchPlaylistIdsAsync("cafe", otherUser)).Count,
            "playlist-cards" => (
                await repository.GetPlaylistCardsByIdsAsync([playlistId], otherUser)
            ).Count,
            "album-ids" => (await repository.SearchAlbumIdsAsync("resume", otherUser)).Count,
            "album-cards" => (await repository.GetAlbumCardsByIdsAsync([albumId], otherUser)).Count,
            "artist-ids" => (await repository.SearchArtistIdsAsync("beyonce", otherUser)).Count,
            "artist-cards" => (
                await repository.GetArtistCardsByIdsAsync([artistId], otherUser)
            ).Count,
            "track-ids" => (await repository.SearchTrackIdsAsync("deja vu", otherUser)).Count,
            "track-cards" => (
                await repository.SearchTrackCardsAsync([trackId], otherUser, "NL")
            ).Count,
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
        int own = kind switch
        {
            "playlist-ids" => (
                await repository.SearchPlaylistIdsAsync("cafe", SeedConstants.UserId)
            ).Count,
            "playlist-cards" => (
                await repository.GetPlaylistCardsByIdsAsync([playlistId], SeedConstants.UserId)
            ).Count,
            "album-ids" => (
                await repository.SearchAlbumIdsAsync("resume", SeedConstants.UserId)
            ).Count,
            "album-cards" => (
                await repository.GetAlbumCardsByIdsAsync([albumId], SeedConstants.UserId)
            ).Count,
            "artist-ids" => (
                await repository.SearchArtistIdsAsync("beyonce", SeedConstants.UserId)
            ).Count,
            "artist-cards" => (
                await repository.GetArtistCardsByIdsAsync([artistId], SeedConstants.UserId)
            ).Count,
            "track-ids" => (
                await repository.SearchTrackIdsAsync("deja vu", SeedConstants.UserId)
            ).Count,
            "track-cards" => (
                await repository.SearchTrackCardsAsync([trackId], SeedConstants.UserId, "NL")
            ).Count,
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };

        Assert.Equal(0, found);
        Assert.Equal(1, own);
    }

    public void Dispose()
    {
        _keepAliveConnection.Close();
        _keepAliveConnection.Dispose();
    }
}
