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
using NoMercy.Database.Queries.Titles;
using NoMercy.Database.Viewers;
using NoMercy.NmSystem.Domain;
using NoMercy.NmSystem.Information;
using NoMercy.Pages.Media.Cards;
using NoMercy.Pages.Media.Info.Remote;

namespace NoMercy.Pages.Media.Info;

/// <summary>The person a page is about: as TMDB knows them, else as the server stored them.</summary>
public sealed class PersonPageProvider(
    RemotePeople remote,
    PersonDetailQueries stored,
    IServerConfiguration config,
    Viewer viewer
)
{
    /// <summary>The person with the credits the viewer may see, or null when there is nobody to show.</summary>
    public async Task<PersonRecord?> FindAsync(int id, CancellationToken ct)
    {
        PersonRecord? person = await remote.FindAsync(id, ct)
            ?? await stored.Record(id, viewer.Language, ct);

        return person switch
        {
            null => null,
            _ when config.ShowAdultContent => person,
            { IsAdult: true } => null,
            _ => person with { Credits = [.. person.Credits.Where(credit => !credit.IsAdult)] },
        };
    }

    /// <summary>The person with the cards of the titles the viewer can play.</summary>
    public async Task<PersonTitles?> TitlesAsync(int id, CancellationToken ct)
    {
        if (await FindAsync(id, ct) is not { } person)
            return null;

        List<TitleCardRow> playable = await stored.Playable(
            IdsOf(person, MediaTypes.MovieMediaType),
            IdsOf(person, MediaTypes.TvMediaType),
            viewer.Language,
            ct
        );

        return new(person, playable.Select(PageCard.From).ToDictionary(card => card.Shows));
    }

    private static List<int> IdsOf(PersonRecord person, string kind) =>
        [
            .. person
                .Credits.Where(credit => credit.Kind == kind)
                .Select(credit => credit.TitleId)
                .Distinct(),
        ];
}
