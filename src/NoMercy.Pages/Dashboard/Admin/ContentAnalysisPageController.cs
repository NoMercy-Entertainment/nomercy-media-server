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
using NoMercy.Database.Queries.Dashboard;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Forms;
using NoMercy.Pages.Dashboard.Tables;
using NoMercy.Rune;

namespace NoMercy.Pages.Dashboard.Admin;

/// <summary>What the file picker sends: the words to look for, and how to sort.</summary>
public sealed record VideoFileRequest : TableSort
{
    [JsonProperty("search")]
    public string? Search { get; init; }
}

/// <summary>What the analysis forms send. Each form reads the fields it needs.</summary>
public sealed record AnalysisForm
{
    [JsonProperty("video_file_id")]
    public string? VideoFileId { get; init; }

    [JsonProperty("season_id")]
    public int SeasonId { get; init; }

    [JsonProperty("stream_index")]
    public int StreamIndex { get; init; }

    [JsonProperty("language")]
    public string? Language { get; init; }

    [JsonProperty("translate_to_english")]
    public bool TranslateToEnglish { get; init; }
}

/// <summary>The on-demand content analysis probes, beside the content-analysis routes. Only a caller who may run analysis sees or runs them.</summary>
[Authorize(Policy = MediaPermissionKeys.AnalysisRun)]
[Tags("Dashboard Content Analysis")]
[Page("pages/dashboard/content-analysis", Title = "nav.content_analysis")]
public class ContentAnalysisPageController(
    VideoFileQueries files,
    IContentAnalysisRuns runs,
    DashboardTableSettings settings
) : DashboardPage
{
    public const string CropId = "analysis-crop";
    public const string OcrId = "analysis-ocr";
    public const string TranscribeId = "analysis-transcribe";
    public const string IntroId = "analysis-intro";
    public const string NeedsLanguage = "language is required";
    private const string VideoFileIdLabel = "dashboard.content_analysis.video_file_id";

    private static readonly TableView<VideoFileRow> View = new(
        MediaPermissionKeys.AnalysisRun,
        [
            new("filename", "dashboard.content_analysis.file", ColumnKind.Text, row =>
                row.Filename
            ),
            new("quality", "common.quality", ColumnKind.Text, row => row.Quality),
            new("duration", "common.duration", ColumnKind.Text, row => row.Duration),
            new("movie_id", "dashboard.content_analysis.movie", ColumnKind.Number, row =>
                row.MovieId switch
                {
                    { } id => Raw.Number(id),
                    _ => null,
                }
            ),
            new("episode_id", "dashboard.content_analysis.episode", ColumnKind.Number, row =>
                row.EpisodeId switch
                {
                    { } id => Raw.Number(id),
                    _ => null,
                }
            ),
        ],
        row => $"file_{row.Id}",
        new() { Key = "filename" }
    );

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad)]
    public Task<NMDataTable?> Files([FromBody] VideoFileRequest? request) =>
        TableOf(
            View.Right,
            async () => await files.Files(request?.Search, settings.RowLimit, Aborted),
            View.Columns,
            row => View.Key(row).ToString() ?? string.Empty,
            request,
            View.Fallback
        );

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad)]
    public NMContainer? Forms() =>
        ClientInfo.Account.Can(MediaPermissionKeys.AnalysisRun) switch
        {
            true => FormFields.Group(
                FormOf(
                    "dashboard.content_analysis.detect_crop",
                    CropId,
                    nameof(Crop),
                    FormFields.Text("video_file_id", VideoFileIdLabel)
                ),
                FormOf(
                    "dashboard.content_analysis.read_bitmap_subtitles",
                    OcrId,
                    nameof(Ocr),
                    FormFields.Text("video_file_id", VideoFileIdLabel),
                    FormFields.Number("stream_index", "dashboard.content_analysis.stream_index"),
                    FormFields.Text("language", "common.language")
                ),
                FormOf(
                    "dashboard.content_analysis.transcribe_audio",
                    TranscribeId,
                    nameof(Transcribe),
                    FormFields.Text("video_file_id", VideoFileIdLabel),
                    FormFields.Text("language", "common.language"),
                    FormFields.Toggle(
                        "translate_to_english",
                        "dashboard.content_analysis.translate_to_english",
                        false
                    )
                ),
                FormOf(
                    "dashboard.content_analysis.find_intro",
                    IntroId,
                    nameof(QueueIntro),
                    FormFields.Number("season_id", "dashboard.content_analysis.season_id")
                )
            ),
            false => null,
        };

    [HttpPost("crop")]
    public Task<WriteAnswer> Crop([FromBody] AnalysisForm form) =>
        Answer(runs.Crop(FileOf(form), Aborted));

    [HttpPost("ocr")]
    public Task<WriteAnswer> Ocr([FromBody] AnalysisForm form) =>
        Answer(runs.Ocr(FileOf(form), form.StreamIndex, LanguageOf(form), Aborted));

    [HttpPost("transcribe")]
    public Task<WriteAnswer> Transcribe([FromBody] AnalysisForm form) =>
        Answer(runs.Transcribe(FileOf(form), LanguageOf(form), form.TranslateToEnglish, Aborted));

    [HttpPost("intro")]
    public Task<WriteAnswer> QueueIntro([FromBody] AnalysisForm form) =>
        Answer(runs.QueueIntro(form.SeasonId, Aborted));

    private async Task<WriteAnswer> Answer(Task<WriteResult<string>> run)
    {
        WriteResult<string> result = await run;
        result.OrThrow();

        return await Tell(Change.Of<VideoFileRow>(), Words.Verbatim(result.Message));
    }

    private static Ulid FileOf(AnalysisForm form) =>
        RowKeys.UlidOf(FormFields.Required(form.VideoFileId, "video_file_id"));

    private static string LanguageOf(AnalysisForm form) =>
        FormFields.Required(form.Language, "language");

    private static NMContainer FormOf(
        Text title,
        string id,
        string method,
        params IComponent[] fields
    ) =>
        FormFields.Form(
            title,
            UiActions.Request<ContentAnalysisPageController>(id, method),
            fields
        );
}
