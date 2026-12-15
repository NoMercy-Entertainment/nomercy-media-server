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
using NoMercy.Database.Queries.Music;
using NoMercy.Tests.Repositories.Infrastructure;
using Xunit;

namespace NoMercy.Tests.Repositories;

[Trait("Category", "Music")]
public class MusicRecentlyPlayedTests : IDisposable
{
    private const string FirstAlbum = "AM";
    private const string SecondAlbum = "OK Computer";

    private readonly IDbContextFactory<MediaContext> _factory;
    private readonly SqliteConnection _connection;
    private readonly MediaContext _context;

    public MusicRecentlyPlayedTests()
    {
        (_factory, _connection) = TestMediaContextFactory.CreateFactory();
        _context = _factory.CreateDbContext();
        MusicRepositoryTests.SeedMusicData(_context);
    }

    private async Task PlayAlbumLast(string albumName, DateTime playedAt)
    {
        List<Guid> trackIds = await _context
            .AlbumTrack.Where(link => link.Album.Name == albumName)
            .Select(link => link.TrackId)
            .ToListAsync();

        await _context
            .MusicPlays.Where(play => trackIds.Contains(play.TrackId))
            .ExecuteUpdateAsync(setters => setters.SetProperty(play => play.CreatedAt, playedAt));
    }

    [Fact]
    public async Task RecentlyPlayedAlbums_TwoPlayedAlbums_ListsTheLatestPlayFirst()
    {
        await PlayAlbumLast(FirstAlbum, new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        await PlayAlbumLast(SecondAlbum, new(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc));

        List<MusicCardRow> row = await new MusicQueries(_factory).RecentlyPlayedAlbums(
            SeedConstants.UserId,
            10,
            default
        );

        row.Select(card => card.Name).Should().Equal(SecondAlbum, FirstAlbum);
    }

    [Fact]
    public async Task RecentlyPlayedAlbums_PlaysOfAnotherUser_ListsNothing()
    {
        List<MusicCardRow> row = await new MusicQueries(_factory).RecentlyPlayedAlbums(
            Guid.NewGuid(),
            10,
            default
        );

        row.Should().BeEmpty();
    }

    [Fact]
    public async Task RecentlyPlayedAlbums_RowSizeOne_KeepsOnlyTheLatest()
    {
        await PlayAlbumLast(FirstAlbum, new(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc));
        await PlayAlbumLast(SecondAlbum, new(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc));

        List<MusicCardRow> row = await new MusicQueries(_factory).RecentlyPlayedAlbums(
            SeedConstants.UserId,
            1,
            default
        );

        row.Select(card => card.Name).Should().Equal(FirstAlbum);
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }
}
