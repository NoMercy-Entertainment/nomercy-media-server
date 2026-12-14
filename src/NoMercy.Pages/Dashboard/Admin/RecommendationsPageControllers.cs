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

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json;
using NoMercy.Authorization;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Tables;
using NoMercy.Problems;
using NoMercy.Rune;

namespace NoMercy.Pages.Dashboard.Admin;

/// <summary>The counts the recommendation engine reports, beside GET recommendations/diagnostics. Only a caller who sees the server status reads them.</summary>
[Authorize(Policy = MediaPermissionKeys.ServerStatus)]
[Tags("Dashboard Recommendations")]
[Page("pages/dashboard/recommendations", Title = "Recommendations")]
public class RecommendationsPageController(IRecommendationInsight insight) : DashboardPage
{
    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad)]
    public Task<NMDataTable?> Diagnostics([FromBody] TableSort? sort) =>
        FactsOf(
            MediaPermissionKeys.ServerStatus,
            async () => Facts(await insight.Diagnostics(Aborted)),
            sort
        );

    private static IEnumerable<FactRow> Facts(RecommendationDiagnostics found) =>
    [
        new("libraries", "Libraries", string.Join(", ", found.Libraries)),
        new("anime_by_library_type", "Anime by library type", Raw.Number(found.AnimeByLibraryType)),
        new("anime_by_media_type", "Anime by media type", Raw.Number(found.AnimeByMediaType)),
        new("total_recs_with_tv", "Recommendations with a show", Raw.Number(found.TotalRecsWithTv)),
        new("anime_recs_by_media_type", "Anime recommendations", Raw.Number(found.AnimeRecsByMediaType)),
        new("total_sim_with_tv", "Similar titles with a show", Raw.Number(found.TotalSimWithTv)),
        new("anime_sim_by_media_type", "Anime similar titles", Raw.Number(found.AnimeSimByMediaType)),
        new("sample_anime_ids", "Sample anime ids", string.Join(", ", found.SampleAnimeIds)),
        new("sample_recs_count", "Sample recommendations", Raw.Number(found.SampleRecsCount)),
    ];
}

/// <summary>What a client sends to the recommendation detail slots: the kind and the id of the title, and how to sort.</summary>
public sealed record RecommendationRequest : TableSort
{
    [JsonProperty("type")] public string? Type { get; init; }
    [JsonProperty("id")] public int Id { get; init; }
}

/// <summary>One recommended title and what led to it, beside GET recommendations/{type}/{id}.</summary>
[Tags("Dashboard Recommendation Detail")]
[Page("pages/dashboard/recommendations/detail", Title = "Recommendation")]
public class RecommendationDetailPageController(IRecommendationInsight insight) : DashboardPage
{
    public const string BadType = "Type must be 'movie', 'tv', or 'anime'";
    public const string Missing = "Recommendation not found";

    private static readonly string[] Types = ["movie", "tv", "anime"];

    private static readonly IReadOnlyList<Column<RecommendationSource>> Sources =
    [
        new("id", "Id", ColumnKind.Number, row => Raw.Number(row.Id)),
        new("title", "Title", ColumnKind.Text, row => row.Title),
    ];

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad)]
    public Task<NMDataTable?> Detail([FromBody] RecommendationRequest? request) =>
        FactsOf(
            MediaPermissionKeys.MediaRead,
            async () => Facts(await Found(request)),
            request
        );

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad)]
    public Task<NMDataTable?> BecauseYouHave([FromBody] RecommendationRequest? request) =>
        TableOf(
            MediaPermissionKeys.MediaRead,
            async () => (await Found(request)).BecauseYouHave,
            Sources,
            row => $"source_{row.Id}",
            request,
            new() { Key = "title" }
        );

    private async Task<RecommendationDetail> Found(RecommendationRequest? request)
    {
        if (request?.Type is null || !Types.Contains(request.Type))
            throw new ServerError(ProblemCatalogue.Request.Malformed, BadType);

        return await insight.Detail(
                ClientInfo.Account.UserId(),
                request.Type,
                request.Id,
                ClientInfo.Country,
                ClientInfo.Language,
                Aborted
            )
            ?? throw new ServerError(ProblemCatalogue.Content.NotFound, Missing);
    }

    private static IEnumerable<FactRow> Facts(RecommendationDetail found) =>
    [
        new("id", "Id", Raw.Number(found.Id)),
        new("title", "Title", found.Title),
        new("media_type", "Type", found.MediaType),
        new("year", "Year", found.Year is { } year ? Raw.Number(year) : null),
        new("vote_average", "Vote average", found.VoteAverage is { } vote ? Raw.Number(vote) : null),
        new("genres", "Genres", string.Join(", ", found.Genres)),
        new("overview", "Overview", found.Overview),
        new("poster", "Poster", found.Poster),
        new("backdrop", "Backdrop", found.Backdrop),
        new("logo", "Logo", found.Logo),
    ];
}
