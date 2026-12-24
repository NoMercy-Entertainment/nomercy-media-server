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
using NoMercy.Database.Models.People;
using NoMercy.Database.Queries.Movies;
using NoMercy.Database.Queries.Titles;
using NoMercy.Database.Queries.TvShows;
using NoMercy.Database.Viewers;
using NoMercy.NmSystem.Extensions;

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
        string.IsNullOrEmpty(ExternalIdsJson) switch
        {
            true => null,
            false => JsonConvert.DeserializeObject<TmdbPersonExternalIds>(ExternalIdsJson),
        };
}

/// <summary>One person and the titles they act in or helped make, in the libraries the user may see.</summary>
public sealed class PersonDetailQueries(ViewerContexts contexts)
{
    public async Task<PersonFacts?> Facts(int id, CancellationToken ct)
    {
        await using MediaContext context = await contexts.Open(ct);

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

    /// <summary>The person with their portraits and their credits, as the server stored them.</summary>
    public async Task<PersonRecord?> Record(int id, string? language, CancellationToken ct)
    {
        if (await Facts(id, ct) is not { } facts)
            return null;

        await using MediaContext context = await contexts.Open(ct);
        Extras extras = await ExtrasOf(context, id, language).FirstAsync(ct);

        return new(
            Facts: facts with
            {
                Biography = extras.Biography.OrWhenEmpty(facts.Biography),
            },
            IsAdult: extras.IsAdult,
            Gender: extras.Gender,
            Pictures: extras.Pictures,
            Credits: await StoredCredits.Of(context, id, ct)
        );
    }

    private static IQueryable<Extras> ExtrasOf(MediaContext context, int id, string? language) =>
        context
            .People.Where(person => person.Id == id)
            .Select(person => new Extras(
                person.Adult,
                person.TmdbGender,
                person
                    .Translations.Where(translation => translation.Iso6391 == language)
                    .Select(translation => translation.Biography)
                    .FirstOrDefault(),
                person
                    .Images.OrderByDescending(image => image.VoteAverage)
                    .Select(image => image.FilePath)
                    .ToList()
            ))
            .AsNoTracking();

    /// <summary>The cards of the titles among these that the viewer can play, in title order.</summary>
    public async Task<List<TitleCardRow>> Playable(
        IReadOnlyCollection<int> movieIds,
        IReadOnlyCollection<int> tvIds,
        string? language,
        CancellationToken ct
    )
    {
        await using MediaContext context = await contexts.Open(ct);

        return await TitleLists.PlayableByTitle(
            context.Movies.Among(movieIds),
            context.Tvs.Among(tvIds),
            language,
            ct
        );
    }

    /// <summary>The titles the person acts in, in title order.</summary>
    public Task<List<TitleCardRow>> Acting(int id, string? language, CancellationToken ct) =>
        Credits(id, language, credit => credit.Casts, ct);

    /// <summary>The titles the person helped make, in title order.</summary>
    public Task<List<TitleCardRow>> Making(int id, string? language, CancellationToken ct) =>
        Credits(id, language, credit => credit.Crews, ct);

    private async Task<List<TitleCardRow>> Credits(
        int id,
        string? language,
        Func<PersonCredits, IQueryable<TitleLink>> pick,
        CancellationToken ct
    )
    {
        await using MediaContext context = await contexts.Open(ct);
        IQueryable<TitleLink> links = pick(new(context, id));

        return await TitleLists.PlayableByTitle(
            context.Movies.Where(movie => links.Any(link => link.MovieId == movie.Id)),
            context.Tvs.Where(tv => links.Any(link => link.TvId == tv.Id)),
            language,
            ct
        );
    }

    private sealed record Extras(
        bool IsAdult,
        TmdbGender Gender,
        string? Biography,
        List<string> Pictures
    );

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
