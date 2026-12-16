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
using NoMercy.Database.Queries.Compiling;
using NoMercy.Database.Queries.Movies;
using NoMercy.Database.Queries.Paging;
using NoMercy.Database.Queries.Titles;
using NoMercy.Database.Queries.TvShows;
using NoMercy.Database.Viewers;
using NoMercy.NmSystem.Extensions;

namespace NoMercy.Database.Queries.Libraries;

/// <summary>
/// The title lists of libraries for who asks, each one composed query of single, scalar rows.
/// The caller says who asks and how many cards one part holds.
/// </summary>
public sealed class LibraryQueries(ViewerContexts contexts)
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

    /// <summary>The letters of the index ("#", "A" to "Z") that hold a title of this library, in index order.</summary>
    public async Task<List<string>> Letters(Guid userId, Ulid libraryId, CancellationToken ct)
    {
        await using MediaContext context = await contexts.Open(ct);

        List<string> firsts = await context
            .Movies.InLibrary(libraryId)
            .Playable()
            .Select(movie => movie.TitleSort.Substring(0, 1))
            .Concat(
                context
                    .Tvs.InLibrary(libraryId)
                    .ListedInLibrary()
                    .Select(show => show.TitleSort.Substring(0, 1))
            )
            .Distinct()
            .ToListAsync(ct);

        HashSet<string> held = [.. firsts.Select(AlphaBucket.LetterFor)];

        return [.. AlphaBucket.Buckets.Where(held.Contains)];
    }

    /// <summary>The asker's media libraries in the owner's order, each with its title count.</summary>
    public async Task<List<LibraryRow>> Libraries(Guid userId, CancellationToken ct)
    {
        await using MediaContext context = await contexts.Open(ct);

        return await context
            .Libraries.VisibleTo(userId)
            .WithMedia()
            .InOwnerOrder()
            .Select(LibraryShapes.AsRow)
            .AsNoTracking()
            .AsSingleQuery()
            .ToListAsync(ct);
    }

    /// <summary>The asker's media libraries for the app menu, in the order the database holds them.</summary>
    public async Task<List<LibraryMenuRow>> Menu(Guid userId, CancellationToken ct)
    {
        await using MediaContext context = await contexts.Open(ct);

        return await context
            .Libraries.AsNoTracking()
            .VisibleTo(userId)
            .WithMedia()
            .Select(LibraryShapes.AsMenuRow)
            .ToListAsync(ct);
    }

    // The hot slot of every library row, compiled once from the page bricks.
    private static readonly Func<
        MediaContext,
        Ulid,
        string?,
        int,
        IAsyncEnumerable<TitleCardRow>
    > NewestMovies = CompiledBricks.Compile(
        (MediaContext context, Ulid libraryId, string? language, int count) =>
            context
                .Movies.AsNoTracking()
                .AsSingleQuery()
                .InLibrary(libraryId)
                .Playable()
                .Newest()
                .Take(count)
                .AsPlacedCardRow(language)
    );

    private static readonly Func<
        MediaContext,
        Ulid,
        string?,
        int,
        IAsyncEnumerable<TitleCardRow>
    > NewestShows = CompiledBricks.Compile(
        (MediaContext context, Ulid libraryId, string? language, int count) =>
            context
                .Tvs.AsNoTracking()
                .AsSingleQuery()
                .InLibrary(libraryId)
                .ListedInLibrary()
                .Newest()
                .Take(count)
                .AsPlacedCardRow(language)
    );

    /// <summary>The <paramref name="count"/> newest movies and shows of one library; movies first, newest first.</summary>
    public async Task<List<TitleCardRow>> NewestInLibrary(
        Guid userId,
        Ulid libraryId,
        string? language,
        int count,
        CancellationToken ct
    )
    {
        await using MediaContext context = await contexts.Open(ct);

        List<TitleCardRow> rows = await NewestMovies(context, libraryId, language, count)
            .ToListAsync(ct);
        rows.AddRange(await NewestShows(context, libraryId, language, count).ToListAsync(ct));

        return rows;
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
        await using MediaContext context = await contexts.Open(ct);

        IQueryable<TitleCardRow> rows = context
            .Movies.InLibrary(libraryId)
            .Playable()
            .AsCardRow(language)
            .Concat(context.Tvs.InLibrary(libraryId).ListedInLibrary().AsCardRow(language));

        if (letter is not null)
            rows = rows.FromLetter(letter);

        return await rows.After(cursor, partSize).AsNoTracking().AsSingleQuery().ToListAsync(ct);
    }
}
