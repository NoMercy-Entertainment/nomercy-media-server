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

using Microsoft.EntityFrameworkCore;
using NoMercy.Database;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Queries.Movies;
using NoMercy.Database.Queries.Paging;
using NoMercy.Database.Queries.Titles;
using NoMercy.Database.Queries.TvShows;

namespace NoMercy.Database.Queries.Libraries;

/// <summary>
/// The title lists of libraries for who asks, each one composed query of single, scalar rows.
/// The caller says who asks and how many cards one part holds.
/// </summary>
public sealed class LibraryQueries(IDbContextFactory<MediaContext> contextFactory)
{
    /// <summary>The movies and shows of a library in title order, the part after <paramref name="cursor"/>.</summary>
    public Task<List<TitleCardRow>> Titles(
        Guid userId,
        Ulid libraryId,
        int partSize,
        TitleCursor cursor,
        CancellationToken ct
    ) => LoadAsync(userId, libraryId, null, null, partSize, cursor, ct);

    /// <summary>The titles of a library under one letter, in <paramref name="language"/>, the part after <paramref name="cursor"/>.</summary>
    public Task<List<TitleCardRow>> LetterTitles(
        Guid userId,
        Ulid libraryId,
        string letter,
        string? language,
        int partSize,
        TitleCursor cursor,
        CancellationToken ct
    ) => LoadAsync(userId, libraryId, letter, language, partSize, cursor, ct);

    /// <summary>The asker's media libraries in the owner's order, each with its title count.</summary>
    public async Task<List<LibraryRow>> Libraries(Guid userId, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context
            .Libraries.VisibleTo(userId)
            .WithMedia()
            .InOwnerOrder()
            .Select(LibraryShapes.AsRow)
            .AsNoTracking()
            .AsSingleQuery()
            .ToListAsync(ct);
    }

    /// <summary>The <paramref name="count"/> newest movies and shows of each library the asker sees; movies first, newest first.</summary>
    public async Task<List<TitleCardRow>> NewestPerLibrary(
        Guid userId,
        int count,
        CancellationToken ct
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context
            .Movies.VisibleTo(userId)
            .Playable()
            .NewestPerLibrary(count)
            .Select(MovieShapes.AsCardRow(null).Placed())
            .Concat(
                context
                    .Tvs.VisibleTo(userId)
                    .ListedInLibrary()
                    .NewestPerLibrary(count)
                    .Select(TvShapes.AsCardRow(null).Placed())
            )
            .OrderBy(row => row.Kind)
            .ThenByDescending(row => row.Added)
            .ThenBy(row => row.Id)
            .AsNoTracking()
            .AsSingleQuery()
            .ToListAsync(ct);
    }

    private async Task<List<TitleCardRow>> LoadAsync(
        Guid userId,
        Ulid libraryId,
        string? letter,
        string? language,
        int partSize,
        TitleCursor cursor,
        CancellationToken ct
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        IQueryable<TitleCardRow> rows = context
            .Movies.InLibrary(libraryId)
            .VisibleTo(userId)
            .Playable()
            .Select(MovieShapes.AsCardRow(language))
            .Concat(
                context
                    .Tvs.InLibrary(libraryId)
                    .VisibleTo(userId)
                    .ListedInLibrary()
                    .Select(TvShapes.AsCardRow(language))
            );

        if (letter is not null)
            rows = rows.FromLetter(letter);

        return await rows.After(cursor, partSize).AsNoTracking().AsSingleQuery().ToListAsync(ct);
    }
}
