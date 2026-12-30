// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using NoMercy.Database.Models.People;
using NoMercy.Database.Models.TvShows;

namespace NoMercy.Database.Queries.People;

public static class PersonImportEdits
{
    public static Task Store(MediaContext context, IEnumerable<Person> people) =>
        context
            .People.UpsertRange(people.ToArray())
            .On(person => new { person.Id })
            .WhenMatched(UpdatePerson)
            .RunAsync();

    private static readonly Expression<Func<Person, Person, Person>> UpdatePerson = (
        stored,
        incoming
    ) =>
        new()
        {
            Id = incoming.Id,
            Adult = incoming.Adult,
            AlsoKnownAs = incoming.AlsoKnownAs,
            Biography = incoming.Biography,
            BirthDay = incoming.BirthDay,
            DeathDay = incoming.DeathDay,
            _externalIds = incoming._externalIds,
            TmdbGender = incoming.TmdbGender,
            Homepage = incoming.Homepage,
            ImdbId = incoming.ImdbId,
            KnownForDepartment = incoming.KnownForDepartment,
            Name = incoming.Name,
            PlaceOfBirth = incoming.PlaceOfBirth,
            Popularity = incoming.Popularity,
            Profile = incoming.Profile,
            TitleSort = incoming.Name,
        };

    public static Task StoreCreatorAsync(MediaContext context, Creator creator)
    {
        return context
            .Creators.Upsert(creator)
            .On(c => new { c.TvId, c.PersonId })
            .WhenMatched(
                (stored, incoming) => new() { TvId = incoming.TvId, PersonId = incoming.PersonId }
            )
            .RunAsync();
    }

    public static Task StoreGuestStarsAsync(MediaContext context, IEnumerable<GuestStar> guestStars)
    {
        return context
            .GuestStars.UpsertRange(guestStars.ToArray())
            .On(c => new { c.CreditId, c.EpisodeId })
            .WhenMatched(
                (stored, incoming) =>
                    new()
                    {
                        Id = incoming.Id,
                        CreditId = incoming.CreditId,
                        PersonId = incoming.PersonId,
                        EpisodeId = incoming.EpisodeId,
                    }
            )
            .RunAsync();
    }

    public static Task StoreRoles(MediaContext context, IEnumerable<Role> roles)
    {
        return context
            .Roles.UpsertRange(roles.ToArray())
            .On(p => new { p.CreditId })
            .WhenMatched(
                (stored, incoming) =>
                    new()
                    {
                        EpisodeCount = incoming.EpisodeCount,
                        Character = incoming.Character,
                        Order = incoming.Order,
                        CreditId = incoming.CreditId,
                    }
            )
            .RunAsync();
    }

    public static Task StoreJobs(MediaContext context, IEnumerable<Job> jobs)
    {
        return context
            .Jobs.UpsertRange(jobs.ToArray())
            .On(p => new { p.CreditId })
            .WhenMatched(
                (stored, incoming) =>
                    new()
                    {
                        Task = incoming.Task,
                        CreditId = incoming.CreditId,
                        EpisodeCount = incoming.EpisodeCount,
                        Order = incoming.Order,
                    }
            )
            .RunAsync();
    }

    public static List<int> GetIds(MediaContext context) =>
        context.People.Select(person => person.Id).ToList();
}
