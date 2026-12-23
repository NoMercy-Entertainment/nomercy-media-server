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

namespace NoMercy.Pages.Media.Info.Remote;

/// <summary>The info page of a title the server does not hold, in the same rows a held title has.</summary>
public sealed record RemoteTitle
{
    public required InfoHeroRow Hero { get; init; }
    public required List<PersonRow> Cast { get; init; }
    public required List<PersonRow> Crew { get; init; }
    public required List<PersonRow> WriterAndDirector { get; init; }
    public required List<TitlePicture> Posters { get; init; }
    public required List<TitlePicture> Backdrops { get; init; }
    public required List<TitleCardRow> Recommendations { get; init; }
    public required List<TitleCardRow> Similar { get; init; }

    /// <summary>The seasons of a show in order, without the specials; a movie has none.</summary>
    public required int[] SeasonNumbers { get; init; }
}
