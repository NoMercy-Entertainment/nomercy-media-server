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

/// <summary>The data of the movie and show pages. Every method is one database read; empty or null for a title the user cannot see.</summary>
public sealed class InfoPageProvider(
    TitleInfoQueries infoQueries,
    TitleQueries titleQueries,
    TitleHeadQueries headQueries,
    SeasonEpisodeQueries episodeQueries
)
{
    public Task<TitleCardRow?> Title(
        Guid userId,
        string kind,
        int id,
        string? language,
        CancellationToken ct
    ) => infoQueries.Title(userId, kind, id, language, ct);

    public Task<TitleHeadFacts?> Facts(
        Guid userId,
        string kind,
        int id,
        string country,
        CancellationToken ct
    ) => headQueries.Facts(userId, kind, id, country, ct);

    public Task<bool> IsLiked(Guid userId, string kind, int id, CancellationToken ct) =>
        titleQueries.IsLiked(userId, kind, id, ct);

    public Task<bool> OnWatchList(Guid userId, string kind, int id, CancellationToken ct) =>
        infoQueries.OnWatchList(userId, kind, id, ct);

    public Task<List<PersonRow>> Cast(Guid userId, string kind, int id, CancellationToken ct) =>
        infoQueries.Cast(userId, kind, id, ct);

    public Task<List<PersonRow>> Crew(Guid userId, string kind, int id, CancellationToken ct) =>
        infoQueries.Crew(userId, kind, id, ct);

    public Task<List<SeasonRow>> Seasons(Guid userId, string kind, int id, CancellationToken ct) =>
        infoQueries.Seasons(userId, kind, id, ct);

    public Task<List<TitleCardRow>> Related(
        Guid userId,
        RelatedKind related,
        string kind,
        int id,
        string? language,
        CancellationToken ct
    ) => infoQueries.Related(userId, related, kind, id, language, ct);

    public Task<List<EpisodeRow>> Episodes(
        Guid userId,
        int showId,
        string? language,
        CancellationToken ct
    ) => episodeQueries.Episodes(userId, showId, null, language, ct);
}
