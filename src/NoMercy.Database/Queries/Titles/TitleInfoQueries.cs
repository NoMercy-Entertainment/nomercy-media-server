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
using NoMercy.Database.Models.People;
using NoMercy.Database.Queries.Movies;
using NoMercy.Database.Queries.People;
using NoMercy.Database.Queries.TvShows;
using NoMercy.NmSystem.Domain;

namespace NoMercy.Database.Queries.Titles;

/// <summary>Which stored list of related titles to read.</summary>
public enum RelatedKind
{
    Recommendations,
    Similar,
}

/// <summary>One season of a show, as the season card shows it.</summary>
public sealed record SeasonRow(int SeasonNumber, string? Title, string? Poster, int EpisodeCount);

/// <summary>The blocks of one movie or show page. Every read is empty for a title the user cannot see.</summary>
public sealed class TitleInfoQueries(IDbContextFactory<MediaContext> contextFactory)
{
    /// <summary>The card of the title itself, or null when the user cannot see it.</summary>
    public async Task<TitleCardRow?> Card(
        Guid userId,
        string kind,
        int id,
        string? language,
        CancellationToken ct
    ) =>
        (
            await Seen(userId, kind, id, ct, context => CardsOf(context, kind, [id], language, ct))
        ).FirstOrDefault();

    /// <summary>Whether the title is on the watch list of the user.</summary>
    public async Task<bool> OnWatchList(Guid userId, string kind, int id, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context.WatchListItems.AnyAsync(
            item =>
                item.UserId == userId
                && (kind == MediaTypes.TvMediaType ? item.TvId == id : item.MovieId == id),
            ct
        );
    }

    /// <summary>The people who act in the title, by the order of their role, each once.</summary>
    public Task<List<PersonRow>> Cast(Guid userId, string kind, int id, CancellationToken ct) =>
        Seen(
            userId,
            kind,
            id,
            ct,
            context =>
                PeopleOf(
                    context
                        .Casts.Where(cast =>
                            kind == MediaTypes.TvMediaType ? cast.TvId == id : cast.MovieId == id
                        )
                        .OrderBy(cast => cast.Role.Order)
                        .ThenBy(cast => cast.Id)
                        .Select(cast => cast.Person),
                    ct
                )
        );

    /// <summary>The people who made the title, by the order of their job, each once.</summary>
    public Task<List<PersonRow>> Crew(Guid userId, string kind, int id, CancellationToken ct) =>
        Seen(
            userId,
            kind,
            id,
            ct,
            context =>
                PeopleOf(
                    context
                        .Crews.Where(crew =>
                            kind == MediaTypes.TvMediaType ? crew.TvId == id : crew.MovieId == id
                        )
                        .OrderBy(crew => crew.Job.Order)
                        .ThenBy(crew => crew.Id)
                        .Select(crew => crew.Person),
                    ct
                )
        );

    /// <summary>The seasons of a show, in order. A movie has none.</summary>
    public Task<List<SeasonRow>> Seasons(Guid userId, string kind, int id, CancellationToken ct) =>
        Seen(
            userId,
            kind,
            id,
            ct,
            context =>
                context
                    .Seasons.Where(season => kind == MediaTypes.TvMediaType && season.TvId == id)
                    .OrderBy(season => season.SeasonNumber)
                    .Select(season => new SeasonRow(
                        season.SeasonNumber,
                        season.Title,
                        season.Poster,
                        season.EpisodeCount
                    ))
                    .AsNoTracking()
                    .ToListAsync(ct)
        );

    /// <summary>The related titles the user owns and can play, in the stored order. Adult movies stay out.</summary>
    public Task<List<TitleCardRow>> Related(
        Guid userId,
        RelatedKind related,
        string kind,
        int id,
        string? language,
        CancellationToken ct
    ) =>
        Seen<TitleCardRow>(
            userId,
            kind,
            id,
            ct,
            async context =>
            {
                List<int> stored = await StoredIds(context, related, kind, id, ct);
                List<int> owned = await Owned(context, userId, kind, stored, ct);
                List<TitleCardRow> cards = await CardsOf(context, kind, owned, language, ct);

                return
                [
                    .. stored
                        .Select(one => cards.FirstOrDefault(card => card.Id == one))
                        .OfType<TitleCardRow>(),
                ];
            }
        );

    private async Task<List<T>> Seen<T>(
        Guid userId,
        string kind,
        int id,
        CancellationToken ct,
        Func<MediaContext, Task<List<T>>> read
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        if (!await Sees(context, userId, kind, id, ct))
            return [];

        return await read(context);
    }

    private static Task<List<int>> StoredIds(
        MediaContext context,
        RelatedKind related,
        string kind,
        int id,
        CancellationToken ct
    )
    {
        IQueryable<StoredRelation> rows = related switch
        {
            RelatedKind.Recommendations => context.Recommendations.Select(row => new StoredRelation
            {
                Id = row.Id,
                MediaId = row.MediaId,
                TvFromId = row.TvFromId,
                MovieFromId = row.MovieFromId,
            }),
            _ => context.Similar.Select(row => new StoredRelation
            {
                Id = row.Id,
                MediaId = row.MediaId,
                TvFromId = row.TvFromId,
                MovieFromId = row.MovieFromId,
            }),
        };

        return rows.Where(row =>
                kind == MediaTypes.TvMediaType ? row.TvFromId == id : row.MovieFromId == id
            )
            .OrderBy(row => row.Id)
            .Select(row => row.MediaId)
            .ToListAsync(ct);
    }

    // A member-initialized projection, because EF cannot compare a member of a constructor call.
    private sealed class StoredRelation
    {
        public int Id { get; init; }
        public int MediaId { get; init; }
        public int? TvFromId { get; init; }
        public int? MovieFromId { get; init; }
    }

    private static Task<List<int>> Owned(
        MediaContext context,
        Guid userId,
        string kind,
        List<int> ids,
        CancellationToken ct
    ) =>
        kind switch
        {
            MediaTypes.TvMediaType => context
                .Tvs.VisibleTo(userId)
                .Playable()
                .Where(tv => ids.Contains(tv.Id))
                .Select(tv => tv.Id)
                .ToListAsync(ct),
            _ => context
                .Movies.VisibleTo(userId)
                .Playable()
                .Where(movie => ids.Contains(movie.Id) && !movie.Adult)
                .Select(movie => movie.Id)
                .ToListAsync(ct),
        };

    private static Task<List<TitleCardRow>> CardsOf(
        MediaContext context,
        string kind,
        List<int> ids,
        string? language,
        CancellationToken ct
    ) =>
        kind switch
        {
            MediaTypes.TvMediaType => TitleLists.CardsOf(context, [], ids, language, ct),
            _ => TitleLists.CardsOf(context, ids, [], language, ct),
        };

    private static Task<bool> Sees(
        MediaContext context,
        Guid userId,
        string kind,
        int id,
        CancellationToken ct
    ) =>
        kind switch
        {
            MediaTypes.TvMediaType => context.Tvs.VisibleTo(userId).AnyAsync(tv => tv.Id == id, ct),
            _ => context.Movies.VisibleTo(userId).AnyAsync(movie => movie.Id == id, ct),
        };

    private static async Task<List<PersonRow>> PeopleOf(
        IQueryable<Person> ordered,
        CancellationToken ct
    )
    {
        List<PersonRow> rows = await ordered
            .Select(person => new PersonRow(
                person.Id,
                person.Name,
                person.Profile,
                person._colorPalette
            ))
            .AsNoTracking()
            .ToListAsync(ct);

        return [.. rows.DistinctBy(row => row.Id)];
    }
}
