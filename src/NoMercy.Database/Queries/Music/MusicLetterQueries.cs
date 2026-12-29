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

using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using NoMercy.Database.Models.Music;

namespace NoMercy.Database.Queries.Music;

/// <summary>
/// The music lists behind a letter: every artist or album of the libraries a user sees, and the
/// user's playlists. Each one query of flat card rows, in the order today's lists use.
/// </summary>
public sealed class MusicLetterQueries(IDbContextFactory<MediaContext> contextFactory)
{
    private static readonly Expression<Func<Artist, string>> ArtistKey = artist =>
        artist.TitleSort ?? artist.Name;

    private static readonly Expression<Func<Album, string>> AlbumKey = album =>
        album.TitleSort ?? album.Name;

    /// <summary>The artists of the letter (null is all of them), by sort name; one card per id and per name.</summary>
    public async Task<List<MusicCardRow>> Artists(Guid userId, string? letter, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        List<MusicCardRow> rows = await ListedArtists(context, userId)
            .InLetter(ArtistKey, letter)
            .OrderBy(ArtistKey)
            .ThenBy(artist => artist.Id)
            .AsCards()
            .AsNoTracking()
            .AsSingleQuery()
            .ToListAsync(ct);

        return await ArtistCardCovers.FillAsync(
            context,
            [
                .. rows.DistinctBy(row => row.Id)
                    .DistinctBy(row => row.Name.Trim().ToLowerInvariant()),
            ],
            ct
        );
    }

    /// <summary>The albums of the letter (null is all of them) with a playable track that has a length, by sort name.</summary>
    public async Task<List<MusicCardRow>> Albums(Guid userId, string? letter, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await ListedAlbums(context, userId)
            .InLetter(AlbumKey, letter)
            .OrderBy(AlbumKey)
            .ThenBy(album => album.Id)
            .AsCards()
            .AsNoTracking()
            .AsSingleQuery()
            .ToListAsync(ct);
    }

    /// <summary>The letters that <see cref="Artists"/> has a card for.</summary>
    public async Task<List<string>> ArtistLetters(Guid userId, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await ListedArtists(context, userId).LettersAsync(ArtistKey, ct);
    }

    /// <summary>The letters that <see cref="Albums"/> has a card for.</summary>
    public async Task<List<string>> AlbumLetters(Guid userId, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await ListedAlbums(context, userId).LettersAsync(AlbumKey, ct);
    }

    private static IQueryable<Artist> ListedArtists(MediaContext context, Guid userId) =>
        context
            .Artists.Where(artist => artist.Library.LibraryUsers.Any(link => link.UserId == userId))
            .Playable();

    private static IQueryable<Album> ListedAlbums(MediaContext context, Guid userId) =>
        context
            .Albums.Where(album => album.Library.LibraryUsers.Any(link => link.UserId == userId))
            .Where(album =>
                album
                    .AlbumTrack.AsQueryable()
                    .Where(TrackAvailability.AlbumTrackIsPlayable)
                    .Any(link => link.Track.Duration != null)
            );

    /// <summary>Every playlist of the user, by name.</summary>
    public async Task<List<MusicCardRow>> Playlists(Guid userId, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context
            .Playlists.Where(playlist => playlist.UserId == userId)
            .OrderBy(playlist => playlist.Name)
            .ThenBy(playlist => playlist.Id)
            .AsCards()
            .AsNoTracking()
            .AsSingleQuery()
            .ToListAsync(ct);
    }
}
