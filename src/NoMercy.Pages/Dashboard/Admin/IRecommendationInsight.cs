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

namespace NoMercy.Pages.Dashboard.Admin;

/// <summary>The counts the recommendation engine reports about its own data.</summary>
public sealed record RecommendationDiagnostics(
    IReadOnlyList<string> Libraries,
    int AnimeByLibraryType,
    int AnimeByMediaType,
    int TotalRecsWithTv,
    int AnimeRecsByMediaType,
    int TotalSimWithTv,
    int AnimeSimByMediaType,
    IReadOnlyList<int> SampleAnimeIds,
    int SampleRecsCount
);

/// <summary>One recommended title and the titles in the library that led to it.</summary>
public sealed record RecommendationDetail(
    int Id,
    string? Title,
    string? Overview,
    string? Poster,
    string? Backdrop,
    string? Logo,
    string MediaType,
    int? Year,
    double? VoteAverage,
    IReadOnlyList<string> Genres,
    IReadOnlyList<RecommendationSource> BecauseYouHave
);

/// <summary>A title the user has that led to a recommendation.</summary>
public sealed record RecommendationSource(int Id, string? Title);

/// <summary>What the recommendation pages read from the engine. The server implements it.</summary>
public interface IRecommendationInsight
{
    Task<RecommendationDiagnostics> Diagnostics(CancellationToken cancellationToken);

    /// <summary>The detail of one title for one user, or null when the engine knows none.</summary>
    Task<RecommendationDetail?> Detail(
        Guid userId,
        string type,
        int id,
        string country,
        string language,
        CancellationToken cancellationToken
    );
}
