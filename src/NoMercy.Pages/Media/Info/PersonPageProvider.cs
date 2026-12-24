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
using NoMercy.Database.Viewers;
using NoMercy.NmSystem.Information;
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
}
