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

using System.Diagnostics.CodeAnalysis;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json;
using NoMercy.Authorization;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Queries.Dashboard;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Forms;
using NoMercy.Pages.Dashboard.Tables;
using NoMercy.Rune;

namespace NoMercy.Pages.Dashboard.Encoding;

/// <summary>What the profile form sends: the plain fields and one JSON text for each section.</summary>
public sealed record EncoderProfileEditForm
{
    [JsonProperty("id")]
    public string? Id { get; init; }

    [JsonProperty("name")]
    public string? Name { get; init; }

    [JsonProperty("description")]
    public string? Description { get; init; }

    [JsonProperty("author")]
    public string? Author { get; init; }

    [JsonProperty("tags")]
    public string? Tags { get; init; }

    [JsonProperty("video")]
    public string? Video { get; init; }

    [JsonProperty("audio")]
    public string? Audio { get; init; }

    [JsonProperty("subtitles")]
    public string? Subtitles { get; init; }

    [JsonProperty("ladder")]
    public string? Ladder { get; init; }

    [JsonProperty("hls_derivatives")]
    public string? HlsDerivatives { get; init; }

    [JsonProperty("subtitle_acquisition")]
    public string? SubtitleAcquisition { get; init; }

    public EncoderProfileForm ToForm() =>
        new(
            Name,
            Description,
            Author,
            Tags,
            new Dictionary<string, string>
            {
                ["Video"] = Video ?? string.Empty,
                ["Audio"] = Audio ?? string.Empty,
                ["Subtitles"] = Subtitles ?? string.Empty,
                ["Ladder"] = Ladder ?? string.Empty,
                ["HlsDerivatives"] = HlsDerivatives ?? string.Empty,
                ["SubtitleAcquisition"] = SubtitleAcquisition ?? string.Empty,
            }
        );
}

/// <summary>One encoding profile as a form. Only a caller who manages the encoder reads or saves it.</summary>
[Authorize(Policy = MediaPermissionKeys.EncoderManage)]
[Tags("Dashboard Encoder Profile Edit")]
[Page("pages/dashboard/encoderprofiles/{id}", Title = "dashboard.encoder.edit_profile")]
public class EncoderProfileEditPageController(EncoderQueries queries, IEncoderProfileForms forms)
    : DashboardPage
{
    public const string SaveId = "save-encoder-profile";

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<EncodingPreset>]
    public async Task<NMContainer?> Form(string id)
    {
        if (!ClientInfo.Account.Can(MediaPermissionKeys.EncoderManage))
            return null;

        Ulid key = RowKeys.UlidOf(id);
        EncoderProfileDetail? profile = await queries.Profile(key, Aborted);
        IReadOnlyDictionary<string, string>? sections = await forms.Sections(key, Aborted);

        if (profile is null || sections is null)
            return null;

        return FormFields.Form(
            Words.Verbatim(profile.Name),
            UiActions.Request<EncoderProfileEditPageController>(SaveId, nameof(Save), null, id),
            [
                .. PlainFields(profile),
                .. SectionFieldsOf(sections),
            ]
        );
    }

    [HttpPost("save")]
    public async Task<WriteAnswer> Save([FromBody] EncoderProfileEditForm form)
    {
        Ulid id = RowKeys.UlidOf(FormFields.Required(form.Id, "id"));
        WriteResult<bool> result = await forms.Save(id, form.ToForm(), Aborted);
        result.OrThrow();

        return await Tell(Change.Of<EncodingPreset>(), Words.Verbatim(result.Message));
    }

    private static IEnumerable<IComponent> PlainFields(EncoderProfileDetail profile) =>
        [
            FormFields.Text("id", "common.id", profile.Id.ToString()),
            FormFields.Text("name", "common.name", profile.Name),
            FormFields.Text(
                "description",
                "common.description",
                profile.Description ?? string.Empty
            ),
            FormFields.Text("author", "common.author", profile.Author ?? string.Empty),
            FormFields.Text("tags", "common.tags", profile.Tags ?? string.Empty),
        ];

    // One JSON text per section, in the order the old screen lists its fieldsets.
    private static IEnumerable<IComponent> SectionFieldsOf(
        IReadOnlyDictionary<string, string> sections
    ) =>
        [
            SectionField("Video", "common.video", "video", sections),
            SectionField("Audio", "common.audio", "audio", sections),
            SectionField("Subtitles", "common.subtitles", "subtitles", sections),
            SectionField("Ladder", "dashboard.encoder.ladder", "ladder", sections),
            SectionField(
                "HlsDerivatives",
                "dashboard.encoder.hls_derivatives",
                "hls_derivatives",
                sections
            ),
            SectionField(
                "SubtitleAcquisition",
                "dashboard.encoder.subtitle_acquisition",
                "subtitle_acquisition",
                sections
            ),
        ];

    private static NMTextField SectionField(
        string name,
        [ConstantExpected] string label,
        string action,
        IReadOnlyDictionary<string, string> sections
    ) => FormFields.Text(action, label, sections[name]);
}
