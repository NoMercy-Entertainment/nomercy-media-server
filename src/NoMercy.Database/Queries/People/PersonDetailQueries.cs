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
using Newtonsoft.Json;
using NoMercy.Database.Queries.Titles;
using NoMercy.Database.Models.People;

namespace NoMercy.Database.Queries.People;

/// <summary>The facts of one person, as the head of their page shows them.</summary>
public sealed record PersonFacts(
    int Id,
    string Name,
    string? Biography,
    DateTime? BirthDay,
    DateTime? DeathDay,
    string? PlaceOfBirth,
    string? Profile,
    string? KnownForDepartment,
    string? ColorPalette,
    string? ExternalIdsJson
)
{
    /// <summary>The ids of the person on other sites, as stored.</summary>
    public TmdbPersonExternalIds? ExternalIds =>
        string.IsNullOrEmpty(ExternalIdsJson)
            switch
        {
            true => null,
            false => JsonConvert.DeserializeObject<TmdbPersonExternalIds>(ExternalIdsJson),
        };
}

/// <summary>One person and the titles they act in or helped make, in the libraries the user may see.</summary>
public sealed class PersonDetailQueries(IDbContextFactory<MediaContext> contextFactory)
{
    public async Task<PersonFacts?> Facts(int id, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context
            .People.Where(person => person.Id == id)
            .Select(person => new PersonFacts(
                person.Id,
                person.Name,
                person.Biography,
                person.BirthDay,
                person.DeathDay,
                person.PlaceOfBirth,
                person.Profile,
                person.KnownForDepartment,
                person._colorPalette,
                person._externalIds
            ))
            .AsNoTracking()
            .FirstOrDefaultAsync(ct);
    }

    /// <summary>The titles the person acts in, in title order.</summary>
    public Task<List<TitleCardRow>> Acting(
        Guid userId,
        int id,
        string? language,
        CancellationToken ct
    ) => Credits(userId, id, language, credit => credit.Casts, ct);

    /// <summary>The titles the person helped make, in title order.</summary>
    public Task<List<TitleCardRow>> Making(
        Guid userId,
        int id,
        string? language,
        CancellationToken ct
    ) => Credits(userId, id, language, credit => credit.Crews, ct);

    private async Task<List<TitleCardRow>> Credits(
        Guid userId,
        int id,
        string? language,
        Func<PersonCredits, IQueryable<TitleLink>> pick,
        CancellationToken ct
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        IQueryable<TitleLink> links = pick(new(context, id));

        return await TitleLists.PlayableByTitle(
            context
                .Movies.VisibleTo(userId)
                .Where(movie => links.Any(link => link.MovieId == movie.Id)),
            context.Tvs.VisibleTo(userId).Where(tv => links.Any(link => link.TvId == tv.Id)),
            language,
            ct
        );
    }

    // A member-initialized projection, because EF cannot compare a member of a constructor call.
    private sealed class TitleLink
    {
        public int? MovieId { get; init; }
        public int? TvId { get; init; }
    }

    private sealed record PersonCredits(MediaContext Context, int PersonId)
    {
        public IQueryable<TitleLink> Casts =>
            Context
                .Casts.Where(cast => cast.PersonId == PersonId)
                .Select(cast => new TitleLink { MovieId = cast.MovieId, TvId = cast.TvId });

        public IQueryable<TitleLink> Crews =>
            Context
                .Crews.Where(crew => crew.PersonId == PersonId)
                .Select(crew => new TitleLink { MovieId = crew.MovieId, TvId = crew.TvId });
    }
}
