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
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Queries.Dashboard;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Forms;
using NoMercy.Pages.Dashboard.Tables;
using NoMercy.Problems;
using NoMercy.Rune;

namespace NoMercy.Pages.Dashboard.Admin;

/// <summary>What the special form sends.</summary>
public sealed record SpecialForm
{
    [JsonProperty("id")]
    public string? Id { get; init; }

    [JsonProperty("title")]
    public string? Title { get; init; }

    [JsonProperty("overview")]
    public string? Overview { get; init; }

    [JsonProperty("poster")]
    public string? Poster { get; init; }

    [JsonProperty("backdrop")]
    public string? Backdrop { get; init; }

    [JsonProperty("logo")]
    public string? Logo { get; init; }

    public SpecialEdit ToEdit() => new(Title, Overview, Poster, Backdrop, Logo);
}

/// <summary>What the playlist form sends: the special and its titles in play order, as JSON text.</summary>
public sealed record SpecialItemsForm
{
    [JsonProperty("id")]
    public string? Id { get; init; }

    [JsonProperty("items")]
    public string? Items { get; init; }
}

/// <summary>One title in the playlist JSON.</summary>
public sealed record SpecialItemJson
{
    [JsonProperty("media_type")]
    public string MediaType { get; init; } = string.Empty;

    [JsonProperty("media_id")]
    public int MediaId { get; init; }

    [JsonProperty("order")]
    public int Order { get; init; }
}

/// <summary>One special: its fields and its playlist, beside the old PATCH specials routes. Only a caller who manages specials sees or changes them.</summary>
[Authorize(Policy = MediaPermissionKeys.SpecialsManage)]
[Tags("Dashboard Special Edit")]
[Page("pages/dashboard/specials/{id}", Title = "dashboard.specials.edit")]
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
            new("order", "common.order", ColumnKind.Number, row => Raw.Number(row.Order)),
            new("media_type", "common.type", ColumnKind.Text, row => row.MediaType),
            new("title", "common.title", ColumnKind.Text, row => row.Title),
            new("show_title", "dashboard.specials.show", ColumnKind.Text, row => row.ShowTitle),
            new("year", "common.year", ColumnKind.Number, row => Raw.Number(row.Year)),
            new("available", "common.available", ColumnKind.State, row => Raw.Flag(row.Available)),
        ],
        row => $"{row.MediaType}_{row.MediaId}",
        new() { Key = "order" }
    );

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<Special>]
    public async Task<NMContainer?> Form(string id)
    {
        if (!ClientInfo.Account.Can(MediaPermissionKeys.SpecialsManage))
            return null;

        SpecialDetail? special = await queries.Special(RowKeys.UlidOf(id), Aborted);

        return special switch
        {
            null => null,
            _ => FormFields.Form(
                Words.Verbatim(special.Title ?? string.Empty),
                UiActions.Request<SpecialEditPageController>(SaveId, nameof(Save), null, id),
                FormFields.Text("id", "common.id", special.Id.ToString()),
                FormFields.Text("title", "common.title", special.Title ?? string.Empty),
                FormFields.Text("overview", "common.overview", special.Overview ?? string.Empty),
                FormFields.Text("poster", "common.poster", special.Poster ?? string.Empty),
                FormFields.Text("backdrop", "common.backdrop", special.Backdrop ?? string.Empty),
                FormFields.Text("logo", "common.logo", special.Logo ?? string.Empty)
            ),
        };
    }

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<Special>]
    public async Task<NMDataTable?> Items(string id, [FromBody] TableSort? sort)
    {
        Ulid special = RowKeys.UlidOf(id);

        return await TableOf(
            View.Right,
            async () => (await queries.Items(special, Aborted)).Take(settings.RowLimit),
            View.Columns,
            row => View.Key(row).ToString() ?? string.Empty,
            sort,
            View.Fallback
        );
    }

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<Special>]
    public async Task<NMContainer?> PlaylistForm(string id)
    {
        if (!ClientInfo.Account.Can(MediaPermissionKeys.SpecialsManage))
            return null;

        IReadOnlyList<SpecialItemRow> rows = await queries.Items(RowKeys.UlidOf(id), Aborted);

        return FormFields.Form(
            "common.playlist",
            UiActions.Request<SpecialEditPageController>(ItemsId, nameof(SaveItems), null, id),
            FormFields.Text("id", "common.id", id),
            FormFields.Text(
                "items",
                "dashboard.specials.titles",
                JsonConvert.SerializeObject(rows.Select(JsonOf))
            )
        );
    }

    [HttpPost("save")]
    public async Task<WriteAnswer> Save([FromBody] SpecialForm form)
    {
        Ulid id = RowKeys.UlidOf(FormFields.Required(form.Id, "id"));
        WriteResult<string> result = await specials.Update(id, form.ToEdit(), Aborted);
        result.OrThrow();

        return await Tell(
            Change.Of<Special>(),
            Words.Verbatim(string.Format(result.Message, result.Data))
        );
    }

    [HttpPost("delete")]
    public async Task<WriteAnswer> Delete([FromBody] SpecialForm form)
    {
        Ulid id = RowKeys.UlidOf(FormFields.Required(form.Id, "id"));

        return await specials.Delete(id, Aborted) switch
        {
            true => await Tell(Change.Of<Special>(), "dashboard.specials.deleted"),
            false => throw new ServerError(ProblemCatalogue.Content.NotFound, "Special not found"),
        };
    }

    [HttpPost("items")]
    public async Task<WriteAnswer> SaveItems([FromBody] SpecialItemsForm form)
    {
        Ulid id = RowKeys.UlidOf(FormFields.Required(form.Id, "id"));
        WriteResult<bool> result = await specials.ReplaceItems(id, ItemsOf(form.Items), Aborted);
        result.OrThrow();

        return await Tell(Change.Of<Special>(), Words.Verbatim(result.Message));
    }

    private static SpecialItemJson JsonOf(SpecialItemRow row) =>
        new()
        {
            MediaType = row.MediaType,
            MediaId = row.MediaId,
            Order = row.Order,
        };

    private static List<SpecialItemChange> ItemsOf(string? json)
    {
        try
        {
            List<SpecialItemJson> items = JsonConvert.DeserializeObject<List<SpecialItemJson>>(
                json ?? "[]"
            ) ?? [];

            return
            [
                .. items.Select(item => new SpecialItemChange(
                    item.MediaType,
                    item.MediaId,
                    item.Order
                )),
            ];
        }
        catch (JsonException)
        {
            throw new ServerError(
                ProblemCatalogue.Request.Malformed,
                "The titles are not a valid list."
            );
        }
    }
}
