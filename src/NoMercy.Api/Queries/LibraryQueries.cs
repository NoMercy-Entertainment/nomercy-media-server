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
using NoMercy.Data.Extensions;
using NoMercy.Data.Queries;
using NoMercy.Data.Queries.Libraries;
using NoMercy.Data.Queries.Movies;
using NoMercy.Data.Queries.TvShows;
using NoMercy.Database;
using NoMercy.Database.Models.TvShows;
using NoMercy.Kit.Own;
using NoMercy.Rune;

namespace NoMercy.Api.Queries;

/// <summary>
/// The title lists of one library for who asks, each slot one composed query of single,
/// scalar rows. One part holds as many cards as the kit grid allows on the screen.
/// </summary>
public sealed class LibraryQueries(IDbContextFactory<MediaContext> contextFactory, ClientInfo client)
{
    private Task<List<TitleCardRow>>? _firstPart;

    public int PartSize => NMGrid.PartSize(client.Device.Screen);

    /// <summary>The movies and shows of a library in title order, the part after <paramref name="cursor"/>.</summary>
    public Task<List<TitleCardRow>> Titles(Ulid libraryId, TitleCursor cursor, CancellationToken ct) =>
        cursor == TitleCursor.Start
            ? _firstPart ??= LoadAsync(libraryId, null, null, cursor, ct)
            : LoadAsync(libraryId, null, null, cursor, ct);

    /// <summary>The titles of a library under one letter, in the asker's language, the part after <paramref name="cursor"/>.</summary>
    public Task<List<TitleCardRow>> LetterTitles(
        Ulid libraryId,
        string letter,
        TitleCursor cursor,
        CancellationToken ct
    ) => LoadAsync(libraryId, letter, client.Language, cursor, ct);

    /// <summary>The mark of the part after <paramref name="part"/>; null when the part was not full.</summary>
    public string? MarkAfter(List<TitleCardRow> part) =>
        part.Count >= PartSize ? TitleCursor.Of(part[^1]).ToMark() : null;

    /// <summary>The asker's media libraries in the owner's order, each with its title count.</summary>
    public async Task<List<LibraryRow>> Libraries(Guid userId, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context
            .Libraries.VisibleTo(userId)
            .WithMedia()
            .InOwnerOrder()
            .Select(LibraryBricks.AsRow)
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
            .Select(MovieBricks.AsCardRow(null).Placed())
            .Concat(
                context
                    .Tvs.VisibleTo(userId)
                    .ListedInLibrary()
                    .NewestPerLibrary(count)
                    .Select(TvBricks.AsCardRow(null).Placed())
            )
            .OrderBy(row => row.Kind)
            .ThenByDescending(row => row.Added)
            .ThenBy(row => row.Id)
            .AsNoTracking()
            .AsSingleQuery()
            .ToListAsync(ct);
    }

    private async Task<List<TitleCardRow>> LoadAsync(
        Ulid libraryId,
        string? letter,
        string? language,
        TitleCursor cursor,
        CancellationToken ct
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        Guid userId = client.Account.Id;

        IQueryable<TitleCardRow> rows = context
            .Movies.InLibrary(libraryId)
            .ForUser(userId)
            .Playable()
            .Select(MovieBricks.AsCardRow(language))
            .Concat(
                context
                    .Tvs.InLibrary(libraryId)
                    .ForUser(userId)
                    .ListedInLibrary()
                    .Select(TvBricks.AsCardRow(language))
            );

        if (letter is not null)
            rows = rows.FromLetter(letter);

        return await rows.After(cursor, PartSize).AsNoTracking().AsSingleQuery().ToListAsync(ct);
    }
}
