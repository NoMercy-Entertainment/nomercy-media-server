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
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Music;

namespace NoMercy.Database.Queries.Music;

// The extra facts of the album and artist heads: the year, the backdrop and the genres.
public sealed partial class MusicDetailQueries
{
    private const string BackgroundType = "background";

    public async Task<MusicInfoRow?> AlbumInfo(Guid userId, Guid id, CancellationToken ct)
    {
        MusicHeadRow? head = await AlbumHead(userId, id, ct);
        if (head is null)
            return null;

        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        int year = await context
            .Albums.AsNoTracking()
            .Where(album => album.Id == id)
            .Select(album => album.Year)
            .FirstOrDefaultAsync(ct);
        IQueryable<MusicGenre> genres = context
            .AlbumMusicGenre.Where(link => link.AlbumId == id)
            .Select(link => link.MusicGenre);

        return new MusicInfoRow(
            head,
            year switch
            {
                0 => null,
                _ => year,
            },
            await Backdrop(context, image => image.AlbumId == id, ct),
            await GenreRefs(genres, ct)
        );
    }

    public async Task<MusicInfoRow?> ArtistInfo(Guid userId, Guid id, CancellationToken ct)
    {
        MusicHeadRow? head = await ArtistHead(userId, id, ct);
        if (head is null)
            return null;

        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        int? year = await context
            .Artists.AsNoTracking()
            .Where(artist => artist.Id == id)
            .Select(artist => artist.Year)
            .FirstOrDefaultAsync(ct);
        IQueryable<MusicGenre> genres = context
            .ArtistMusicGenre.Where(link => link.ArtistId == id)
            .Select(link => link.MusicGenre);

        return new MusicInfoRow(
            head,
            year,
            await Backdrop(context, image => image.ArtistId == id, ct),
            await GenreRefs(genres, ct)
        );
    }

    private static async Task<string?> Backdrop(
        MediaContext context,
        Expression<Func<Image, bool>> owner,
        CancellationToken ct
    )
    {
        List<string> paths = await context
            .Images.AsNoTracking()
            .Where(owner)
            .Where(image => image.Type == BackgroundType)
            .OrderBy(image => image.FilePath)
            .Select(image => image.FilePath)
            .ToListAsync(ct);

        return paths.FirstOrDefault();
    }

    private static async Task<List<MusicRef>> GenreRefs(
        IQueryable<MusicGenre> genres,
        CancellationToken ct
    )
    {
        List<MusicGenre> rows = await genres
            .AsNoTracking()
            .OrderBy(genre => genre.Name)
            .ToListAsync(ct);

        return [.. rows.Select(genre => new MusicRef(genre.Id.ToString(), genre.Name))];
    }
}
