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
using NoMercy.Database.Queries.TvShows;

namespace NoMercy.Pages.Media.Info;

/// <summary>
/// Page data for the viewer of the request; empty or null for a title the viewer cannot see.
/// </summary>
public sealed class InfoPageProvider(
    TitleInfoQueries infoQueries,
    TitleQueries titleQueries,
    TitleHeadQueries headQueries,
    SeasonEpisodeQueries episodeQueries
)
{
    public Task<TitleCardRow?> Title(string kind, int id, CancellationToken ct) =>
        infoQueries.Title(kind, id, ct);

    public Task<InfoHeroRow?> Hero(string kind, int id, CancellationToken ct) =>
        infoQueries.Hero(kind, id, ct);

    public Task<TitleHeadFacts?> Facts(string kind, int id, CancellationToken ct) =>
        headQueries.Facts(kind, id, ct);

    public Task<bool> IsLiked(string kind, int id, CancellationToken ct) =>
        titleQueries.IsLiked(kind, id, ct);

    public Task<bool> OnWatchList(string kind, int id, CancellationToken ct) =>
        infoQueries.OnWatchList(kind, id, ct);

    public Task<List<PersonRow>> Cast(string kind, int id, CancellationToken ct) =>
        infoQueries.Cast(kind, id, ct);

    public Task<List<PersonRow>> Crew(string kind, int id, CancellationToken ct) =>
        infoQueries.Crew(kind, id, ct);

    public Task<List<string>> Images(string kind, int id, string type, CancellationToken ct) =>
        infoQueries.Images(kind, id, type, ct);

    public Task<List<SeasonRow>> Seasons(string kind, int id, CancellationToken ct) =>
        infoQueries.Seasons(kind, id, ct);

    public Task<List<TitleCardRow>> Related(
        RelatedKind related,
        string kind,
        int id,
        CancellationToken ct
    ) => infoQueries.Related(related, kind, id, ct);

    public Task<List<EpisodeRow>> Episodes(int showId, CancellationToken ct) =>
        episodeQueries.Episodes(showId, null, ct);
}
