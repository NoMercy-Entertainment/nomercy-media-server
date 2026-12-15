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
using NoMercy.Kit.Own;
using NoMercy.OpticalMedia.Drives;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Forms;
using NoMercy.Pages.Dashboard.Tables;
using NoMercy.Rune;

namespace NoMercy.Pages.Dashboard.Admin;

/// <summary>What the rip form sends: the drive, the titles as numbers split by commas, and where the files go.</summary>
public sealed record RipForm
{
    [JsonProperty("drive_path")]
    public string? DrivePath { get; init; }

    [JsonProperty("titles")]
    public string? Titles { get; init; }

    [JsonProperty("library_id")]
    public string? LibraryId { get; init; }

    [JsonProperty("folder_id")]
    public string? FolderId { get; init; }

    [JsonProperty("encoding_profile_id")]
    public string? EncodingProfileId { get; init; }

    [JsonProperty("raw_only")]
    public bool RawOnly { get; init; }
}

/// <summary>What the play and title forms send: the drive and the title number.</summary>
public sealed record DiscTitleForm
{
    [JsonProperty("drive_path")]
    public string? DrivePath { get; init; }

    [JsonProperty("title")]
    public string? Title { get; init; }
}

/// <summary>The optical drives, their tray, and the rip of a disc. A person who may only use optical media sees the drives.</summary>
[Authorize(Policy = MediaPermissionKeys.OpticalUse)]
[Tags("Dashboard Ripper")]
[Page("pages/dashboard/ripper", Title = "Ripper")]
public class RipperPageController(IDriveMonitor drives, IRipperWrites writes, IRipperDiscs discs)
    : ActionTablePage<DiscDrive, RipperPageController>
{
    public const string Open = "open";
    public const string Close = "close";
    public const string Stop = "stop";
    public const string RipId = "ripper-rip";
    public const string PlayId = "ripper-play";
    public const string TitleId = "ripper-title";

    protected override string RowPrefix => "drive_";

    protected override Change ActionChange => Change.Of<DiscDrive>();

    protected override IReadOnlyList<RowAction<DiscDrive>> Actions =>
        [
            new(Open, "Open tray", MediaPermissionKeys.OpticalManage, (key, _) =>
                Task.Run(() => writes.OpenTray(key).OrThrow())
            ),
            new(Close, "Close tray", MediaPermissionKeys.OpticalManage, (key, _) =>
                Task.Run(() => writes.CloseTray(key).OrThrow())
            ),
            new(Stop, "Stop playing", MediaPermissionKeys.OpticalUse, async (key, _) =>
                (await discs.Stop(key)).OrThrow()
            ),
        ];

    private static readonly IReadOnlyList<Column<DiscTitleRow>> TitleColumns =
    [
        new("drive", "Drive", ColumnKind.Text, row => row.DrivePath),
        new("index", "Title", ColumnKind.Number, row => Raw.Number(row.Index)),
        new("name", "Name", ColumnKind.Text, row => row.Name),
        new("duration", "Duration", ColumnKind.Duration, row => Raw.Number(row.DurationSeconds)),
        new("main", "Main feature", ColumnKind.State, row => Raw.Flag(row.IsMainFeature)),
    ];

    private static readonly IReadOnlyList<Column<DiscCandidateRow>> CandidateColumns =
    [
        new("drive", "Drive", ColumnKind.Text, row => row.DrivePath),
        new("title", "Match", ColumnKind.Text, row => row.Title),
        new("type", "Type", ColumnKind.Text, row => row.MediaType),
        new("year", "Year", ColumnKind.Number, row =>
            row.Year switch
            {
                { } year => Raw.Number(year),
                _ => null,
            }
        ),
        new("confidence", "Confidence", ColumnKind.Number, row => Raw.Number(row.Confidence)),
    ];

    private static readonly IReadOnlyList<Column<DiscDrive>> Columns =
    [
        new("path", "Drive", ColumnKind.Text, row => row.Path.TrimEnd(Path.DirectorySeparatorChar)),
        new("label", "Label", ColumnKind.Text, row => row.Label),
        new("has_disc", "Has disc", ColumnKind.State, row => Raw.Flag(row.HasDisc)),
        new("disc_type", "Disc type", ColumnKind.Text, row =>
            row.DiscType.ToString().ToLowerInvariant()
        ),
    ];

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad)]
    [UpdateOn<DiscDrive>]
    public Task<NMDataTable?> Drives([FromBody] TableSort? sort) =>
        ActionTableOf(
            MediaPermissionKeys.OpticalUse,
            () => Task.FromResult<IEnumerable<DiscDrive>>(drives.GetDrives()),
            Columns,
            row => row.Path.TrimEnd(Path.DirectorySeparatorChar),
            sort,
            new() { Key = "path" },
            Open,
            Close,
            Stop
        );

    [
        Slot,
        ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv),
        UpdateOn(When.PageLoad),
        UpdateOn<DiscDrive>
    ]
    public Task<NMDataTable?> Titles([FromBody] TableSort? sort) =>
        TableOf(
            MediaPermissionKeys.OpticalUse,
            async () => await discs.Titles(Aborted),
            TitleColumns,
            row => $"{row.DrivePath}|{row.Index}",
            sort,
            new() { Key = "index" }
        );

    [
        Slot,
        ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv),
        UpdateOn(When.PageLoad),
        UpdateOn<DiscDrive>
    ]
    public Task<NMDataTable?> Candidates([FromBody] TableSort? sort) =>
        TableOf(
            MediaPermissionKeys.OpticalUse,
            async () => await discs.Candidates(Aborted),
            CandidateColumns,
            row => $"{row.DrivePath}|{row.StableId}",
            sort,
            new() { Key = "confidence", Descending = true }
        );

    [Slot, ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv), UpdateOn(When.PageLoad)]
    public NMContainer? Play() =>
        FormFields.Group(
            DiscForm("Play a title", PlayId, nameof(StartPlay)),
            DiscForm("Look at a title", TitleId, nameof(ProbeTitle))
        );

    private static NMContainer DiscForm(Text title, string id, string method) =>
        FormFields.Form(
            title,
            UiActions.Request<RipperPageController>(id, method),
            FormFields.Text("drive_path", "Drive"),
            FormFields.Text("title", "Title number")
        );

    [HttpPost("play")]
    public async Task<WriteAnswer> StartPlay([FromBody] DiscTitleForm form)
    {
        DiscPlayback playback = (
            await discs.Play(
                FormFields.Required(form.DrivePath, "drive_path"),
                FormFields.Required(form.Title, "title"),
                ClientInfo.Account.UserId().ToString(),
                [],
                Aborted
            )
        ).OrThrow();

        return await Changed(new Text("Playing. Open {url}", new { url = playback.PlaylistUrl }));
    }

    [HttpPost("title")]
    public async Task<WriteAnswer> ProbeTitle([FromBody] DiscTitleForm form)
    {
        DiscTitleDetail detail = (
            await discs.Title(
                FormFields.Required(form.DrivePath, "drive_path"),
                RowKeys.IntOf(FormFields.Required(form.Title, "title")),
                Aborted
            )
        ).OrThrow();

        return await Changed(
            new Text(
                "{name}: {video} video, {audio} audio, {subtitles} subtitles, {chapters} chapters",
                new
                {
                    name = detail.Name,
                    video = detail.VideoStreams,
                    audio = detail.AudioStreams,
                    subtitles = detail.Subtitles,
                    chapters = detail.Chapters,
                }
            )
        );
    }

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad)]
    public NMContainer? Rip() =>
        ClientInfo.Account.Can(MediaPermissionKeys.OpticalManage) switch
        {
            true => FormFields.Group(
                FormFields.Form(
                    "Rip a disc",
                    UiActions.Request<RipperPageController>(RipId, nameof(StartRip)),
                    FormFields.Text("drive_path", "Drive"),
                    FormFields.Text("titles", "Titles, split by commas"),
                    FormFields.Text("library_id", "Library id"),
                    FormFields.Text("folder_id", "Folder id"),
                    FormFields.Text("encoding_profile_id", "Encoding profile id"),
                    FormFields.Toggle("raw_only", "Copy without encoding", false)
                )
            ),
            false => null,
        };

    [Authorize(Policy = MediaPermissionKeys.OpticalManage)]
    [HttpPost("rip")]
    public async Task<WriteAnswer> StartRip([FromBody] RipForm form)
    {
        RipChoice choice = new(
            FormFields.Required(form.DrivePath, "drive_path"),
            TitlesOf(form.Titles),
            RowKeys.UlidOf(FormFields.Required(form.LibraryId, "library_id")),
            RowKeys.UlidOf(FormFields.Required(form.FolderId, "folder_id")),
            form.EncodingProfileId,
            form.RawOnly
        );
        WriteResult<string> result = await writes.Rip(choice, Aborted);
        result.OrThrow();

        return await Changed(Words.Verbatim(result.Message));
    }

    private static int[] TitlesOf(string? titles) =>
        (titles ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(RowKeys.IntOf)
            .ToArray();
}
