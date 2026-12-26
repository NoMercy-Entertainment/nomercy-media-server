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
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Queue;
using NoMercy.Database.Queries.Dashboard;
using NoMercy.Database.Queries.Jobs;
using NoMercy.Encoder.Errors;
using NoMercy.Events.Encoding;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Forms;
using NoMercy.Pages.Dashboard.Tables;
using NoMercy.Rune;

namespace NoMercy.Pages.Dashboard.Encoding;

/// <summary>The jobs of the encoder queues, running first. Only a caller who manages tasks reads them.</summary>
[Authorize(Policy = MediaPermissionKeys.TasksManage)]
[Tags("Dashboard Encoding")]
[Page("pages/dashboard/encoding", Title = "dashboard.encoder.encoding")]
public class EncodingPageController(
    JobQueries queries,
    DashboardTableSettings settings,
    IEncodingQueueWrites writes
) : ActionTablePage<EncoderJobRow, EncodingPageController>
{
    public const string Cancel = "cancel";
    public const string Priority = "priority";
    private const string Missing = "Job not found";

    private static readonly TableSort Running = new() { Key = "status", Descending = true };

    protected override string RowPrefix => "job_";

    protected override Change ActionChange => Change.Of<QueueJob>();

    protected override IReadOnlyList<RowAction<EncoderJobRow>> Actions =>
        [
            new(Cancel, "common.cancel", MediaPermissionKeys.TasksManage, async (key, ct) =>
                RowKeys.Found(await writes.Cancel(RowKeys.IntOf(key), ct), Missing)
            ),
            RowAction<EncoderJobRow>.WithValue(
                Priority,
                "dashboard.encoder.set_priority",
                MediaPermissionKeys.TasksManage,
                async (key, value, ct) =>
                    RowKeys.Found(
                        await writes.SetPriority(RowKeys.IntOf(key), RowKeys.IntValueOf(value), ct),
                        Missing
                    )
            ),
        ];

    private static readonly IReadOnlyList<Column<EncoderJobRow>> Columns =
    [
        new("queue", "dashboard.jobs.queue", ColumnKind.Text, row => row.Queue),
        new("status", "common.status", ColumnKind.State, row =>
            row.Running switch
            {
                true => "running",
                false => "pending",
            }
        ),
        new("priority", "dashboard.encoder.priority", ColumnKind.Number, row =>
            Raw.Number(row.Priority)
        ),
        new("attempts", "common.attempts", ColumnKind.Number, row => Raw.Number(row.Attempts)),
        new("created_at", "dashboard.encoder.queued", ColumnKind.Time, row =>
            Raw.Time(row.CreatedAt)
        ),
    ];

    private static readonly TableView<EncoderJobRow> View = new(
        MediaPermissionKeys.TasksManage,
        Columns,
        row => row.Id,
        Running,
        Cancel,
        Priority
    );

    /// <summary>Progress events change the running rows, so the table loads again on each of them.</summary>
    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<QueueJob>, UpdateOn<EncodingProgressUpdatedEvent>]
    public Task<NMDataTable?> Queue([FromBody] TableSort? sort) =>
        ActionTableOf(View, async () => await queries.Encoder(settings.RowLimit, Aborted), sort);
}

/// <summary>What a client sends to the profiles slot: the sort and the tag to keep.</summary>
public sealed record EncoderProfilesRequest : TableSort
{
    public const string TagField = "tag";

    [JsonProperty(TagField)]
    public string? Tag { get; init; }
}

/// <summary>What the create form sends.</summary>
public sealed record EncoderProfileCreateForm
{
    [JsonProperty("profile_json")]
    public string? ProfileJson { get; init; }

    [JsonProperty("parent_id")]
    public string? ParentId { get; init; }

    [JsonProperty("name")]
    public string? Name { get; init; }

    [JsonProperty("tags")]
    public string? Tags { get; init; }

    [JsonProperty("author")]
    public string? Author { get; init; }

    [JsonProperty("description")]
    public string? Description { get; init; }
}

/// <summary>What the check form sends.</summary>
public sealed record EncoderProfileCheckForm
{
    [JsonProperty("profile_json")]
    public string? ProfileJson { get; init; }
}

/// <summary>What the import form sends.</summary>
public sealed record EncoderProfileImportForm
{
    [JsonProperty("profile_json")]
    public string? ProfileJson { get; init; }

    [JsonProperty("url")]
    public string? Url { get; init; }

    [JsonProperty("trust_unsigned")]
    public bool TrustUnsigned { get; init; }
}

/// <summary>The encoding profiles, built-in first. Only a caller who manages the encoder reads them.</summary>
[Authorize(Policy = MediaPermissionKeys.EncoderManage)]
[Tags("Dashboard Encoder Profiles")]
[Page("pages/dashboard/encoderprofiles", Title = "nav.encoder_profiles")]
public class EncoderProfilesPageController(
    EncoderQueries queries,
    DashboardTableSettings settings,
    IEncoderProfileWrites writes,
    IEncoderProfileAdds adds
) : ActionTablePage<EncoderProfileRow, EncoderProfilesPageController>
{
    public const string Delete = "delete";
    public const string Clone = "clone";
    public const string CreateId = "encoder-profile-create";
    public const string ImportId = "encoder-profile-import";
    public const string ValidateId = "encoder-profile-validate";

    private static readonly TableSort ByName = new() { Key = "name", Descending = false };

    protected override string RowPrefix => "profile_";

    protected override Change ActionChange => Change.Of<EncodingPreset>();

    protected override IReadOnlyList<RowAction<EncoderProfileRow>> Actions =>
        [
            new(
                Delete,
                "common.delete",
                MediaPermissionKeys.EncoderManage,
                async (key, ct) => (await writes.Delete(RowKeys.UlidOf(key), ct)).OrThrow(),
                row => !row.IsBuiltIn
            ),
            RowAction<EncoderProfileRow>.WithValue(
                Clone,
                "dashboard.encoder.clone",
                MediaPermissionKeys.EncoderManage,
                async (key, name, ct) =>
                    (await adds.Clone(RowKeys.UlidOf(key), name, null, ct)).OrThrow()
            ),
        ];

    private static readonly IReadOnlyList<Column<EncoderProfileRow>> Columns =
    [
        new("export", "dashboard.encoder.export", ColumnKind.Text, row =>
            $"/api/v1/encoder/profiles/{row.Id}/export"
        ),
        new("name", "common.name", ColumnKind.Text, row => row.Name),
        new("built_in", "common.built_in", ColumnKind.State, row => Raw.Flag(row.IsBuiltIn)),
        new("updated_at", "common.updated", ColumnKind.Time, row => Raw.Time(row.UpdatedAt)),
        new("description", "common.description", ColumnKind.Text, row =>
            row.Description ?? string.Empty
        ),
        new("author", "common.author", ColumnKind.Text, row => row.Author ?? string.Empty),
        new("tags", "common.tags", ColumnKind.Text, row => row.Tags ?? string.Empty),
    ];

    private static readonly TableView<EncoderProfileRow> View = new(
        MediaPermissionKeys.EncoderManage,
        Columns,
        row => row.Id,
        ByName,
        Delete,
        Clone
    );

    [Slot, ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv), UpdateOn(When.PageLoad)]
    public NMContainer? Forms()
    {
        if (!ClientInfo.Account.Can(MediaPermissionKeys.EncoderManage))
            return null;

        IComponent json = FormFields.Text("profile_json", "dashboard.encoder.profile_json");
        return FormFields.Group(
            CreateForm(json),
            ImportForm(json),
            FormOf("dashboard.encoder.check_profile", ValidateId, nameof(Validate), json)
        );
    }

    private static NMContainer CreateForm(IComponent json) =>
        FormOf(
            "dashboard.encoder.create_profile",
            CreateId,
            nameof(Create),
            json,
            FormFields.Text("name", "common.name"),
            FormFields.Text("description", "common.description"),
            FormFields.Text("author", "common.author"),
            FormFields.Text("tags", "common.tags"),
            FormFields.Text("parent_id", "dashboard.encoder.parent_profile_id")
        );

    private static NMContainer ImportForm(IComponent json) =>
        FormOf(
            "dashboard.encoder.import_profile",
            ImportId,
            nameof(Import),
            json,
            FormFields.Text("url", "dashboard.encoder.profile_address"),
            FormFields.Toggle("trust_unsigned", "dashboard.encoder.accept_unsigned", false)
        );

    private static NMContainer FormOf(
        Text title,
        string id,
        string method,
        params IComponent[] fields
    ) =>
        FormFields.Form(
            title,
            UiActions.Request<EncoderProfilesPageController>(id, method),
            fields
        );

    [HttpPost("create")]
    public async Task<WriteAnswer> Create([FromBody] EncoderProfileCreateForm form)
    {
        Ulid? parent = Ulid.TryParse(form.ParentId, out Ulid parsed) switch
        {
            true => parsed,
            false => null,
        };
        NewEncoderProfile profile = new(
            form.Name,
            form.ProfileJson,
            form.Description,
            form.Author,
            form.Tags,
            parent
        );
        return await Stored(await adds.Create(profile, ClientInfo.Account.UserId(), Aborted));
    }

    private async Task<WriteAnswer> Stored(WriteResult<Ulid> result)
    {
        result.OrThrow();
        return await Tell(Change.Of<EncodingPreset>(), Words.Verbatim(result.Message));
    }

    [HttpPost("import")]
    public async Task<WriteAnswer> Import([FromBody] EncoderProfileImportForm form)
    {
        Guid user = ClientInfo.Account.UserId();
        return await Stored(
            await adds.Import(form.ProfileJson, form.Url, form.TrustUnsigned, user, Aborted)
        );
    }

    [HttpPost("validate")]
    public async Task<WriteAnswer> Validate([FromBody] EncoderProfileCheckForm form)
    {
        ValidationEnvelope envelope = adds.Validate(form.ProfileJson);
        return await Tell(
            Change.Of<EncodingPreset>(),
            envelope.Valid switch
            {
                true => "dashboard.encoder.profile_valid",
                false => Words.Verbatim(envelope.Errors[0].Message),
            }
        );
    }

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<EncodingPreset>]
    public Task<NMDataTable?> Profiles([FromBody] EncoderProfilesRequest? request) =>
        ActionTableOf(
            View,
            async () => await queries.Profiles(request?.Tag, settings.RowLimit, Aborted),
            request
        );
}
