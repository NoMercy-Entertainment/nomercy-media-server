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
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Queries.Dashboard;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Forms;
using NoMercy.Pages.Dashboard.Tables;
using NoMercy.Problems;
using NoMercy.Rune;

namespace NoMercy.Pages.Dashboard.Admin;

/// <summary>What a client sends to the special slots: the special to edit, and how to sort its titles.</summary>
public sealed record SpecialRequest : TableSort
{
    [JsonProperty("id")] public string? Id { get; init; }
}

/// <summary>What the special form sends.</summary>
public sealed record SpecialForm
{
    [JsonProperty("id")] public string? Id { get; init; }
    [JsonProperty("title")] public string? Title { get; init; }
    [JsonProperty("overview")] public string? Overview { get; init; }
    [JsonProperty("poster")] public string? Poster { get; init; }
    [JsonProperty("backdrop")] public string? Backdrop { get; init; }
    [JsonProperty("logo")] public string? Logo { get; init; }

    public SpecialEdit ToEdit() => new(Title, Overview, Poster, Backdrop, Logo);
}

/// <summary>What the playlist form sends: the special and its titles in play order, as JSON text.</summary>
public sealed record SpecialItemsForm
{
    [JsonProperty("id")] public string? Id { get; init; }
    [JsonProperty("items")] public string? Items { get; init; }
}

/// <summary>One title in the playlist JSON.</summary>
public sealed record SpecialItemJson
{
    [JsonProperty("media_type")] public string MediaType { get; init; } = string.Empty;
    [JsonProperty("media_id")] public int MediaId { get; init; }
    [JsonProperty("order")] public int Order { get; init; }
}

/// <summary>One special: its fields and its playlist, beside the old PATCH specials routes. Only a caller who manages specials sees or changes them.</summary>
[Authorize(Policy = MediaPermissionKeys.SpecialsManage)]
[Tags("Dashboard Special Edit")]
[Page("pages/dashboard/specials/edit", Title = "Edit special")]
public class SpecialEditPageController(
    SpecialQueries queries,
    ISpecialWrites specials,
    DashboardTableSettings settings
) : DashboardPage
{
    public const string SaveId = "save-special";
    public const string ItemsId = "save-special-items";

    private static readonly TableView<SpecialItemRow> View = new(
        MediaPermissionKeys.SpecialsManage,
        [
            new("order", "Order", ColumnKind.Number, row => Raw.Number(row.Order)),
            new("media_type", "Type", ColumnKind.Text, row => row.MediaType),
            new("title", "Title", ColumnKind.Text, row => row.Title),
            new("show_title", "Show", ColumnKind.Text, row => row.ShowTitle),
            new("year", "Year", ColumnKind.Number, row => row.Year is { } year ? Raw.Number(year) : null),
            new("available", "Available", ColumnKind.State, row => Raw.Flag(row.Available)),
        ],
        row => $"{row.MediaType}_{row.MediaId}",
        new() { Key = "order" }
    );

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<Special>]
    public async Task<NMContainer?> Form([FromBody] SpecialRequest? request)
    {
        if (!ClientInfo.Account.Can(MediaPermissionKeys.SpecialsManage) || request?.Id is null)
            return null;

        SpecialDetail? special = await queries.Special(RowKeys.UlidOf(request.Id), Aborted);

        return special is null
            ? null
            : FormFields.Form(
                special.Title ?? string.Empty,
                UiActions.Request<SpecialEditPageController>(SaveId, nameof(Save)),
                FormFields.Text("id", "Id", special.Id.ToString()),
                FormFields.Text("title", "Title", special.Title ?? string.Empty),
                FormFields.Text("overview", "Overview", special.Overview ?? string.Empty),
                FormFields.Text("poster", "Poster", special.Poster ?? string.Empty),
                FormFields.Text("backdrop", "Backdrop", special.Backdrop ?? string.Empty),
                FormFields.Text("logo", "Logo", special.Logo ?? string.Empty)
            );
    }

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<Special>]
    public async Task<NMDataTable?> Items([FromBody] SpecialRequest? request)
    {
        if (request?.Id is null)
            return null;

        Ulid id = RowKeys.UlidOf(request.Id);

        return await TableOf(
            View.Right,
            async () => (await queries.Items(id, Aborted)).Take(settings.RowLimit),
            View.Columns,
            row => View.Key(row).ToString() ?? string.Empty,
            request,
            View.Fallback
        );
    }

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<Special>]
    public async Task<NMContainer?> PlaylistForm([FromBody] SpecialRequest? request)
    {
        if (!ClientInfo.Account.Can(MediaPermissionKeys.SpecialsManage) || request?.Id is null)
            return null;

        IReadOnlyList<SpecialItemRow> rows = await queries.Items(RowKeys.UlidOf(request.Id), Aborted);

        return FormFields.Form(
            "Playlist",
            UiActions.Request<SpecialEditPageController>(ItemsId, nameof(SaveItems)),
            FormFields.Text("id", "Id", request.Id),
            FormFields.Text("items", "Titles", JsonConvert.SerializeObject(rows.Select(JsonOf)))
        );
    }

    [HttpPost("save")]
    public async Task<WriteAnswer> Save([FromBody] SpecialForm form)
    {
        Ulid id = RowKeys.UlidOf(FormFields.Required(form.Id, "id"));
        WriteResult<string> result = await specials.Update(id, form.ToEdit(), Aborted);
        result.OrThrow();

        return await Tell(Change.Of<Special>(), string.Format(result.Message, result.Data));
    }

    [HttpPost("items")]
    public async Task<WriteAnswer> SaveItems([FromBody] SpecialItemsForm form)
    {
        Ulid id = RowKeys.UlidOf(FormFields.Required(form.Id, "id"));
        WriteResult<bool> result = await specials.ReplaceItems(id, ItemsOf(form.Items), Aborted);
        result.OrThrow();

        return await Tell(Change.Of<Special>(), result.Message);
    }

    private static SpecialItemJson JsonOf(SpecialItemRow row) =>
        new() { MediaType = row.MediaType, MediaId = row.MediaId, Order = row.Order };

    private static List<SpecialItemChange> ItemsOf(string? json)
    {
        try
        {
            List<SpecialItemJson> items =
                JsonConvert.DeserializeObject<List<SpecialItemJson>>(json ?? "[]") ?? [];

            return [.. items.Select(item => new SpecialItemChange(item.MediaType, item.MediaId, item.Order))];
        }
        catch (JsonException)
        {
            throw new ServerError(ProblemCatalogue.Request.Malformed, "The titles are not a valid list.");
        }
    }
}
