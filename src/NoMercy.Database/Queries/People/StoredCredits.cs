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
using NoMercy.NmSystem.Domain;
using NoMercy.NmSystem.Extensions;

namespace NoMercy.Database.Queries.People;

/// <summary>What a person did for the movies and shows this context may see.</summary>
internal static class StoredCredits
{
    /// <summary>The credits of the person, the newest title first.</summary>
    public static async Task<List<PersonCredit>> Of(
        MediaContext context,
        int personId,
        CancellationToken ct
    )
    {
        IQueryable<Link> parts = context
            .Casts.Where(cast => cast.PersonId == personId)
            .Select(cast => new Link
            {
                CreditId = cast.CreditId,
                MovieId = cast.MovieId,
                TvId = cast.TvId,
                Role = cast.Role.Character,
                Episodes = cast.Role.EpisodeCount,
            });
        IQueryable<Link> jobs = context
            .Crews.Where(crew => crew.PersonId == personId)
            .Select(crew => new Link
            {
                CreditId = crew.CreditId,
                MovieId = crew.MovieId,
                TvId = crew.TvId,
                Role = crew.Job.Task,
                Episodes = crew.Job.EpisodeCount,
            });

        return
        [
            .. (await Titled(context, parts, isActing: true, ct))
                .Concat(await Titled(context, jobs, isActing: false, ct))
                .OrderByDescending(credit => credit.Released?.Year ?? 0),
        ];
    }

    private static async Task<IEnumerable<PersonCredit>> Titled(
        MediaContext context,
        IQueryable<Link> links,
        bool isActing,
        CancellationToken ct
    )
    {
        List<PersonCredit> movies = await OfMovies(context, links, isActing).ToListAsync(ct);
        List<PersonCredit> shows = await OfShows(context, links, isActing).ToListAsync(ct);

        return movies.Concat(shows);
    }

    private static IQueryable<PersonCredit> OfMovies(
        MediaContext context,
        IQueryable<Link> links,
        bool isActing
    ) =>
        links
            .Join(
                context.Movies,
                link => link.MovieId,
                movie => movie.Id,
                (link, movie) =>
                    new PersonCredit
                    {
                        CreditId = link.CreditId ?? string.Empty,
                        Kind = MediaTypes.MovieMediaType,
                        TitleId = movie.Id,
                        Title = movie.Title,
                        IsActing = isActing,
                        IsAdult = movie.Adult,
                        Role = link.Role,
                        Released = movie.ReleaseDate,
                        Episodes = link.Episodes ?? 0,
                        Poster = movie.Poster,
                        Backdrop = movie.Backdrop,
                        Fame = movie.Popularity ?? 0,
                    }
            )
            .AsNoTracking();

    private static IQueryable<PersonCredit> OfShows(
        MediaContext context,
        IQueryable<Link> links,
        bool isActing
    ) =>
        links
            .Join(
                context.Tvs,
                link => link.TvId,
                show => show.Id,
                (link, show) =>
                    new PersonCredit
                    {
                        CreditId = link.CreditId ?? string.Empty,
                        Kind = MediaTypes.TvMediaType,
                        TitleId = show.Id,
                        Title = show.Title,
                        IsActing = isActing,
                        Role = link.Role,
                        Released = show.FirstAirDate,
                        Episodes = link.Episodes ?? 0,
                        Poster = show.Poster,
                        Backdrop = show.Backdrop,
                        Fame = show.Popularity ?? 0,
                    }
            )
            .AsNoTracking();

    // A member-initialized projection, because EF cannot join on a member of a constructor call.
    private sealed class Link
    {
        public string? CreditId { get; init; }
        public int? MovieId { get; init; }
        public int? TvId { get; init; }
        public string? Role { get; init; }
        public int? Episodes { get; init; }
    }
}
