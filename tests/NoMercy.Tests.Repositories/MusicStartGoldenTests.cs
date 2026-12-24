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
using NoMercy.Database.Queries.Music;
using NoMercy.Tests.Repositories.Infrastructure;
using Xunit;

namespace NoMercy.Tests.Repositories;

/// <summary>
/// The Rune music start page reads the same items as today's GET /music/start, row by row,
/// on the same music seed. The page shuffles the cards, so a row compares as a set.
/// </summary>
[Trait("Category", "Music")]
public class MusicStartGoldenTests : IDisposable
{
    private const int RowSize = 300;

    private readonly IDbContextFactory<MediaContext> _factory;
    private readonly SqliteConnection _connection;
    private readonly MediaContext _context;

    public MusicStartGoldenTests()
    {
        (_factory, _connection) = TestMediaContextFactory.CreateFactory();
        _context = _factory.CreateDbContext();
        MusicRepositoryTests.SeedMusicData(_context);
        PutTheGenreOnAnAlbum(_context);
    }

    // A genre shows only when an album or artist of the user's libraries carries it.
    private static void PutTheGenreOnAnAlbum(MediaContext context)
    {
        Guid album = context.Albums.Single(candidate => candidate.Name == "AM").Id;
        Guid genre = context.MusicGenres.Single(candidate => candidate.Name == "Rock").Id;
        context.AlbumMusicGenre.Add(new(album, genre));
        context.SaveChanges();
    }

    private Task<MusicStartPageData> Today() =>
        new MusicRepository(_factory, _ => Task.FromResult(false)).GetMusicStartPageAsync(
            SeedConstants.UserId
        );

    private MusicQueries Rune => new(_factory);

    private static string[] Names(IEnumerable<string> names) =>
        [.. names.Order(StringComparer.Ordinal)];

    private static string[] Names(IEnumerable<MusicCardRow> rows) =>
        Names(rows.Select(row => row.Name));

    [Fact]
    public async Task TheTopItems_MatchToday()
    {
        MusicStartPageData today = await Today();

        Assert.Equal(
            today.TopArtist?.Name,
            (await Rune.TopArtist(SeedConstants.UserId, default))?.Name
        );
        Assert.Equal(
            today.TopAlbum?.Name,
            (await Rune.TopAlbum(SeedConstants.UserId, default))?.Name
        );
        Assert.Equal(
            today.TopPlaylist?.Name,
            (await Rune.TopPlaylist(SeedConstants.UserId, default))?.Name
        );
    }

    [Fact]
    public async Task TheFavoriteRows_MatchToday()
    {
        MusicStartPageData today = await Today();

        Assert.Equal(
            Names(today.FavoriteArtists.Select(artist => artist.Name)),
            Names(await Rune.FavoriteArtists(SeedConstants.UserId, RowSize, default))
        );
        Assert.Equal(
            Names(today.FavoriteAlbums.Select(album => album.Name)),
            Names(await Rune.FavoriteAlbums(SeedConstants.UserId, RowSize, default))
        );
        Assert.Equal(
            Names(today.Playlists.Select(playlist => playlist.Name)),
            Names(await Rune.Playlists(SeedConstants.UserId, RowSize, default))
        );
    }

    [Fact]
    public async Task TheLibraryRows_MatchToday()
    {
        MusicStartPageData today = await Today();

        Assert.Equal(
            Names(today.LatestArtists.Select(artist => artist.Name)),
            Names(await Rune.NewestArtists(SeedConstants.UserId, RowSize, default))
        );
        Assert.Equal(
            Names(today.LatestAlbums.Select(album => album.Name)),
            Names(await Rune.NewestAlbums(SeedConstants.UserId, RowSize, default))
        );
        Assert.Equal(
            Names(today.LatestGenres.Select(genre => genre.Name)),
            Names(await Rune.BiggestGenres(SeedConstants.UserId, RowSize, default))
        );
    }

    // Both sides shuffle a row from the same seed, so the row must hold the same cards in the same order before it.
    private const int TodaysRowSize = 36;

    private static string[] InOrder(IEnumerable<MusicCardRow> rows) =>
        [.. rows.Select(row => row.Name)];

    [Fact]
    public async Task TheFavoriteRows_ComeInTodaysOrder()
    {
        MusicStartPageData today = await Today();

        Assert.Equal(
            today.FavoriteArtists.Select(artist => artist.Name),
            InOrder(await Rune.FavoriteArtists(SeedConstants.UserId, TodaysRowSize, default))
        );
        Assert.Equal(
            today.FavoriteAlbums.Select(album => album.Name),
            InOrder(await Rune.FavoriteAlbums(SeedConstants.UserId, TodaysRowSize, default))
        );
        Assert.Equal(
            today.Playlists.Select(playlist => playlist.Name),
            InOrder(await Rune.Playlists(SeedConstants.UserId, TodaysRowSize, default))
        );
    }

    [Fact]
    public async Task TheLibraryRows_ComeInTodaysOrder()
    {
        MusicStartPageData today = await Today();

        Assert.Equal(
            today.LatestArtists.Select(artist => artist.Name),
            InOrder(await Rune.NewestArtists(SeedConstants.UserId, TodaysRowSize, default))
        );
        Assert.Equal(
            today.LatestAlbums.Select(album => album.Name),
            InOrder(await Rune.NewestAlbums(SeedConstants.UserId, TodaysRowSize, default))
        );
        Assert.Equal(
            today.LatestGenres.Select(genre => genre.Name),
            InOrder(await Rune.BiggestGenres(SeedConstants.UserId, TodaysRowSize, default))
        );
    }

    [Fact]
    public async Task TheSeed_FillsEveryLibraryRow()
    {
        MusicStartPageData today = await Today();

        Assert.NotEmpty(today.LatestArtists);
        Assert.NotEmpty(today.LatestAlbums);
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
        GC.SuppressFinalize(this);
    }
}
