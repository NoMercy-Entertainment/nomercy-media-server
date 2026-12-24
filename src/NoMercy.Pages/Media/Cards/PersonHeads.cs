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

using NoMercy.Database.Queries.People;
using NoMercy.Kit.Own;
using static NoMercy.Pages.Media.Cards.HeadOptional;

namespace NoMercy.Pages.Media.Cards;

/// <summary>The head of a person page: the facts of today's GET /person/{id}.</summary>
public static class PersonHeads
{
    private const string DateFormat = "yyyy-MM-dd";

    public static NMPersonHead From(PersonFacts facts)
    {
        NMPersonHead head = new NMPersonHead()
            .WithShows(PageCard.From(facts).Shows)
            .WithPersonId(facts.Id.ToString())
            .WithName(facts.Name);
        head = Set(head, facts.Profile, (own, value) => own.WithProfile(value));
        head = Set(head, facts.Biography, (own, value) => own.WithBiography(value));
        head = Set(head, facts.PlaceOfBirth, (own, value) => own.WithPlaceOfBirth(value));
        head = Set(head, facts.KnownForDepartment, (own, value) => own.WithKnownFor(value));
        head = Set(head, facts.BirthDay?.ToString(DateFormat), (own, value) =>
            own.WithBirthday(value)
        );
        head = Set(head, facts.DeathDay?.ToString(DateFormat), (own, value) =>
            own.WithDeathday(value)
        );

        return facts.ExternalIds switch
        {
            null => head,
            { } ids => head.WithExternalIds(
                new PersonHeadIds(ids.ImdbId, ids.InstagramId, ids.TwitterId, ids.FacebookId)
            ),
        };
    }
}
