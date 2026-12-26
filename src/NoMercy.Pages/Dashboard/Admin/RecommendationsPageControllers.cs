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
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json;
using NoMercy.Authorization;
using NoMercy.Database.Models.Libraries;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Forms;
using NoMercy.Pages.Dashboard.Tables;
using NoMercy.Problems;
using NoMercy.Rune;

namespace NoMercy.Pages.Dashboard.Admin;

/// <summary>The counts the recommendation engine reports, beside GET recommendations/diagnostics. Only a caller who sees the server status reads them.</summary>
[Authorize(Policy = MediaPermissionKeys.ServerStatus)]
[Tags("Dashboard Recommendations")]
[Page(
    "pages/dashboard/recommendations/diagnostics",
    Title = "dashboard.recommendations.diagnostics"
)]
public class RecommendationDiagnosticsPageController(IRecommendationInsight insight) : DashboardPage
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
            new("libraries", "nav.libraries", string.Join(", ", found.Libraries)),
            new(
                "anime_by_library_type",
                "dashboard.recommendations.anime_by_library_type",
                Raw.Number(found.AnimeByLibraryType)
            ),
            new(
                "anime_by_media_type",
                "dashboard.recommendations.anime_by_media_type",
                Raw.Number(found.AnimeByMediaType)
            ),
            new(
                "total_recs_with_tv",
                "dashboard.recommendations.recommendations_with_show",
                Raw.Number(found.TotalRecsWithTv)
            ),
            new(
                "anime_recs_by_media_type",
                "dashboard.recommendations.anime_recommendations",
                Raw.Number(found.AnimeRecsByMediaType)
            ),
            new(
                "total_sim_with_tv",
                "dashboard.recommendations.similar_with_show",
                Raw.Number(found.TotalSimWithTv)
            ),
            new(
                "anime_sim_by_media_type",
                "dashboard.recommendations.anime_similar",
                Raw.Number(found.AnimeSimByMediaType)
            ),
            new(
                "sample_anime_ids",
                "dashboard.recommendations.sample_anime_ids",
                string.Join(", ", found.SampleAnimeIds)
            ),
            new(
                "sample_recs_count",
                "dashboard.recommendations.sample_recommendations",
                Raw.Number(found.SampleRecsCount)
            ),
        ];
}

/// <summary>What the add form sends: the title and, optionally, the library to put it in.</summary>
public sealed record RecommendationAddForm
{
    [JsonProperty("type")]
    public string? Type { get; init; }

    [JsonProperty("id")]
    public string? Id { get; init; }

    [JsonProperty("library_id")]
    public string? LibraryId { get; init; }
}

/// <summary>One recommended title and what led to it, beside GET recommendations/{type}/{id}.</summary>
[Authorize(Policy = MediaPermissionKeys.LibraryManage)]
[Tags("Dashboard Recommendation Detail")]
[Page(
    "pages/dashboard/recommendations/{type}/{id}",
    Title = "dashboard.recommendations.recommendation"
)]
public class RecommendationDetailPageController(
    IRecommendationInsight insight,
    IRecommendationAdds adds
) : DashboardPage
{
    public const string AddId = "recommendation-add";
    public const string BadType = "Type must be 'movie', 'tv', or 'anime'";
    public const string Missing = "Recommendation not found";
    private const string IdLabel = "common.id";

    private static readonly string[] Types = ["movie", "tv", "anime"];

    private static readonly IReadOnlyList<Column<RecommendationSource>> Sources =
    [
        new("id", IdLabel, ColumnKind.Number, row => Raw.Number(row.Id)),
        new("title", "common.title", ColumnKind.Text, row => row.Title),
    ];

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad)]
    public Task<NMDataTable?> Detail(string type, int id, [FromBody] TableSort? sort) =>
        FactsOf(MediaPermissionKeys.MediaRead, async () => Facts(await Found(type, id)), sort);

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad)]
    public Task<NMDataTable?> BecauseYouHave(string type, int id, [FromBody] TableSort? sort) =>
        TableOf(
            MediaPermissionKeys.MediaRead,
            async () => (await Found(type, id)).BecauseYouHave,
            Sources,
            row => $"source_{row.Id}",
            sort,
            new() { Key = "title" }
        );

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad)]
    public NMContainer? Add(string type, int id) =>
        ClientInfo.Account.Can(AddRight(type)) switch
        {
            true => FormFields.Group(
                FormFields.Form(
                    "dashboard.recommendations.add_to_library",
                    UiActions.Request<RecommendationDetailPageController>(
                        AddId,
                        nameof(AddToLibrary),
                        null,
                        type,
                        id
                    ),
                    FormFields.Text("type", "common.type", type),
                    FormFields.Text("id", IdLabel, id.ToString()),
                    FormFields.Text("library_id", "dashboard.recommendations.library_id_or_first")
                )
            ),
            false => null,
        };

    [HttpPost("add")]
    public async Task<WriteAnswer> AddToLibrary([FromBody] RecommendationAddForm form)
    {
        string type = FormFields.Required(form.Type, "type");
        if (!ClientInfo.Account.Can(AddRight(type)))
            throw new ServerError(ProblemCatalogue.Auth.Forbidden, "Not allowed to do this");

        int id = int.Parse(FormFields.Required(form.Id, "id"));
        Ulid? library = Ulid.TryParse(form.LibraryId, out Ulid parsed) switch
        {
            true => parsed,
            false => null,
        };
        WriteResult<string> result = await adds.Add(type, id, library, Aborted);
        result.OrThrow();
        return await Tell(Change.Of<Library>(), Words.Verbatim(result.Message));
    }

    private static string AddRight(string type) =>
        (type == "movie") switch
        {
            true => MediaPermissionKeys.MoviesManage,
            false => MediaPermissionKeys.TvManage,
        };

    private async Task<RecommendationDetail> Found(string type, int id)
    {
        if (!Types.Contains(type))
            throw new ServerError(ProblemCatalogue.Request.Malformed, BadType);

        return await insight.Detail(
            ClientInfo.Account.UserId(),
            type,
            id,
            ClientInfo.Country,
            ClientInfo.Language,
            Aborted
        ) ?? throw new ServerError(ProblemCatalogue.Content.NotFound, Missing);
    }

    private static IEnumerable<FactRow> Facts(RecommendationDetail found) =>
        [
            new("id", IdLabel, Raw.Number(found.Id)),
            new("title", "common.title", found.Title),
            new("media_type", "common.type", found.MediaType),
            new(
                "year",
                "common.year",
                found.Year switch
                {
                    { } year => Raw.Number(year),
                    _ => null,
                }
            ),
            new(
                "vote_average",
                "dashboard.recommendations.vote_average",
                found.VoteAverage switch
                {
                    { } vote => Raw.Number(vote),
                    _ => null,
                }
            ),
            new("genres", "info.genres", string.Join(", ", found.Genres)),
            new("overview", "common.overview", found.Overview),
            new("poster", "common.poster", found.Poster),
            new("backdrop", "common.backdrop", found.Backdrop),
            new("logo", "common.logo", found.Logo),
        ];
}
