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

using NoMercy.Api.DTOs.Media;
using NoMercy.Api.Services;
using NoMercy.Data.Repositories;
using NoMercy.Database.Queries.Recommendations;
using NoMercy.Pages.Dashboard.Admin;

namespace NoMercy.Service.Dashboard;

/// <summary>The same numbers and detail as the old recommendations routes: it reads the same repository and service.</summary>
public sealed class RecommendationInsight(
    IRecommendationRepository repository,
    RecommendationService recommendations
) : IRecommendationInsight
{
    public const string AnimeType = "anime";
    public const string TvType = "tv";

    public async Task<RecommendationDiagnostics> Diagnostics(CancellationToken cancellationToken)
    {
        RecommendationDiagnosticsDto found = await repository.GetDiagnosticsAsync(
            cancellationToken
        );

        return new(
            found.Libraries,
            found.AnimeByLibraryType,
            found.AnimeByMediaType,
            found.TotalRecsWithTv,
            found.AnimeRecsByMediaType,
            found.TotalSimWithTv,
            found.AnimeSimByMediaType,
            found.SampleAnimeIds,
            found.SampleRecsCount
        );
    }

    public async Task<RecommendationDetail?> Detail(
        Guid userId,
        string type,
        int id,
        string country,
        string language,
        CancellationToken cancellationToken
    )
    {
        string resolved = (type == AnimeType) switch
        {
            true => TvType,
            false => type,
        };

        RecommendationDetailDto? found = await recommendations.GetRecommendationDetailAsync(
            userId,
            id,
            resolved,
            country,
            language,
            cancellationToken
        );

        return found switch
        {
            null => null,
            _ => DetailOf(found, type),
        };
    }

    private static RecommendationDetail DetailOf(RecommendationDetailDto found, string type) =>
        new(
            found.Id,
            found.Title,
            found.Overview,
            found.Poster,
            found.Backdrop,
            found.Logo,
            type,
            found.Year,
            found.VoteAverage,
            [.. found.Genres.Select(genre => genre.Name)],
            [
                .. found.BecauseYouHave.Select(
                    source => new global::NoMercy.Pages.Dashboard.Admin.RecommendationSource(
                        source.Id,
                        source.Title
                    )
                ),
            ]
        );
}
