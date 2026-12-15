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

namespace NoMercy.Database.Queries.Dashboard;

/// <summary>The fields of one special the edit form shows.</summary>
public sealed record SpecialDetail(
    Ulid Id,
    string? Title,
    string? Overview,
    string? Poster,
    string? Backdrop,
    string? Logo
);

/// <summary>One title of a special: a movie or an episode, in play order.</summary>
public sealed record SpecialItemRow(
    int Id,
    int Order,
    string MediaType,
    int MediaId,
    string Title,
    int? Year,
    string? ShowTitle,
    bool Available
);

/// <summary>What the special edit page reads.</summary>
public sealed class SpecialQueries(IDbContextFactory<MediaContext> contextFactory)
{
    public const string MovieType = "movie";
    public const string EpisodeType = "episode";

    public async Task<SpecialDetail?> Special(Ulid id, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        return await context
            .Specials.AsNoTracking()
            .Where(special => special.Id == id)
            .Select(special => new SpecialDetail(
                special.Id,
                special.Title,
                special.Overview,
                special.Poster,
                special.Backdrop,
                special.Logo
            ))
            .FirstOrDefaultAsync(ct);
    }

    public async Task<List<SpecialItemRow>> Items(Ulid id, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        List<SpecialItemRow> movies = await Movies(context, id, ct);
        List<SpecialItemRow> episodes = await Episodes(context, id, ct);
        return [.. movies.Concat(episodes).OrderBy(row => row.Order)];
    }

    private static Task<List<SpecialItemRow>> Movies(MediaContext context, Ulid id, CancellationToken ct) =>
        context
            .SpecialItems.AsNoTracking()
            .Where(item => item.SpecialId == id && item.Movie != null)
            .Select(item => new SpecialItemRow(
                item.Id,
                item.Order,
                MovieType,
                item.Movie!.Id,
                item.Movie.Title,
                item.Movie.ReleaseDate == null ? null : item.Movie.ReleaseDate.Value.Year,
                null,
                item.Movie.VideoFiles.Any()
            ))
            .ToListAsync(ct);

    private static Task<List<SpecialItemRow>> Episodes(MediaContext context, Ulid id, CancellationToken ct) =>
        context
            .SpecialItems.AsNoTracking()
            .Where(item => item.SpecialId == id && item.Episode != null)
            .Select(item => new SpecialItemRow(
                item.Id,
                item.Order,
                EpisodeType,
                item.Episode!.Id,
                item.Episode.Title ?? string.Empty,
                item.Episode.AirDate == null ? null : item.Episode.AirDate.Value.Year,
                item.Episode.Tv.Title,
                item.Episode.VideoFiles.Any()
            ))
            .ToListAsync(ct);
}
