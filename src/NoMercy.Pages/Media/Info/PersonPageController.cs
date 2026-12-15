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

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NoMercy.Authorization;
using NoMercy.Database.Queries.People;
using NoMercy.Database.Queries.Titles;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media.Cards;
using NoMercy.Pages.Media.Changes;
using NoMercy.Rune;
using Library = NoMercy.Database.Models.Libraries.Library;

namespace NoMercy.Pages.Media.Info;

/// <summary>
/// One person as a Rune page, beside today's GET /person/{id}: their head, then the titles they act in
/// and the titles they helped make, from the libraries the user may see.
/// </summary>
[Tags("Media")]
[Page("pages/person/{id}")]
public class PersonPageController(PersonDetailQueries people) : MediaPage
{
    public const string ActingTitle = "Acting";
    public const string MakingTitle = "Crew";

    private Guid UserId => ClientInfo.Account.UserId();

    [Slot]
    [NotFoundWhenEmpty]
    [UpdateOn(When.PageLoad)]
    public async Task<NMPersonHead?> Head(string id)
    {
        PersonFacts? facts = await people.Facts(RouteId.Number(id), Aborted);

        return facts switch
        {
            null => null,
            _ => PersonHeads.From(facts),
        };
    }

    [Slot]
    [UpdateOn<Library>]
    [Words(ActingTitle)]
    public async Task<NMCarousel?> Acting(string id) =>
        CardRows.From(
            ActingTitle,
            (await people.Acting(UserId, RouteId.Number(id), ClientInfo.Language, Aborted)).Select(
                PageCard.From
            )
        );

    [Slot]
    [UpdateOn<Library>]
    [Words(MakingTitle)]
    public async Task<NMCarousel?> Making(string id) =>
        CardRows.From(
            MakingTitle,
            (await people.Making(UserId, RouteId.Number(id), ClientInfo.Language, Aborted)).Select(
                PageCard.From
            )
        );
}
