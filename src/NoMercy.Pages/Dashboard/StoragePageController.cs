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
using Newtonsoft.Json.Linq;
using NoMercy.Authorization;
using NoMercy.Database.Models.Storage;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Forms;
using NoMercy.Pages.Dashboard.Tables;
using NoMercy.Problems;
using NoMercy.Rune;

namespace NoMercy.Pages.Dashboard;

/// <summary>What the storage form sends: no id creates a driver, an id edits it. A blank part of an edit stays as it is.</summary>
public sealed record DriverForm
{
    [JsonProperty("id")]
    public string? Id { get; init; }

    [JsonProperty("name")]
    public string? Name { get; init; }

    [JsonProperty("type")]
    public string? Type { get; init; }

    [JsonProperty("config")]
    public string? Config { get; init; }

    [JsonProperty("access_key")]
    public string? AccessKey { get; init; }

    [JsonProperty("secret_key")]
    public string? SecretKey { get; init; }

    public bool IsNew => string.IsNullOrWhiteSpace(Id);

    public DriverInput ToInput() => new(Blank(Name), Blank(Type), ConfigObject(), Secret());

    private static string? Blank(string? text) =>
        string.IsNullOrWhiteSpace(text) switch
        {
            true => null,
            false => text.Trim(),
        };

    private JObject? ConfigObject()
    {
        if (string.IsNullOrWhiteSpace(Config))
            return null;

        try
        {
            return JObject.Parse(Config);
        }
        catch (JsonReaderException)
        {
            throw new ServerError(ProblemCatalogue.Request.Malformed, "config is not valid JSON");
        }
    }

    private DriverSecret? Secret() =>
        (Blank(AccessKey), Blank(SecretKey)) switch
        {
            (null, null) => null,
            (var access, var secret) => new(access ?? string.Empty, secret ?? string.Empty),
        };
}

/// <summary>The storage drivers of this server, with a form to add or edit one. Only a caller who may read drivers sees them; managing needs its own right.</summary>
[Authorize(Policy = MediaPermissionKeys.DriversRead)]
[Tags("Dashboard Storage")]
[Page("pages/dashboard/storage", Title = "Storage")]
public class StoragePageController(IDriverWrites writes)
    : ActionTablePage<DriverView, StoragePageController>
{
    public const string Delete = "delete";
    public const string SaveId = "save-driver";

    private static readonly TableSort ByName = new() { Key = "name", Descending = false };

    private static readonly IReadOnlyList<Column<DriverView>> Columns =
    [
        new("name", "Name", ColumnKind.Text, row => row.Name),
        new("type", "Type", ColumnKind.Text, row => row.Type),
        new("config", "Settings", ColumnKind.Text, row =>
            row.Config?.ToString(Formatting.None) ?? string.Empty
        ),
        new("credentials", "Credentials set", ColumnKind.State, row =>
            Raw.Flag(row.CredentialsConfigured)
        ),
        new("system", "Built in", ColumnKind.State, row => Raw.Flag(row.IsSystem)),
        new("folders", "Folders", ColumnKind.Number, row => Raw.Number(row.FolderCount)),
        new("created_at", "Added", ColumnKind.Time, row => Raw.Time(row.CreatedAt.UtcDateTime)),
    ];

    protected override string RowPrefix => "driver_";

    protected override Change ActionChange { get; } = Change.Of<Driver>();

    protected override IReadOnlyList<RowAction<DriverView>> Actions =>
        [
            new(
                Delete,
                "Delete driver",
                MediaPermissionKeys.DriversManage,
                async (key, ct) => (await writes.Delete(RowKeys.UlidOf(key), ct)).OrThrow(),
                row => !row.IsSystem
            ),
        ];

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<Driver>]
    public Task<NMDataTable?> Drivers([FromBody] TableSort? sort) =>
        ActionTableOf(
            MediaPermissionKeys.DriversRead,
            async () => await writes.List(Aborted),
            Columns,
            row => row.Id,
            sort,
            ByName,
            Delete
        );

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<Driver>]
    public async Task<NMContainer?> Editor()
    {
        if (!ClientInfo.Account.Can(MediaPermissionKeys.DriversManage))
            return null;

        IReadOnlyList<DriverView> drivers = await writes.List(Aborted);

        return FormFields.Form(
            "Add or edit a driver",
            UiActions.Request<StoragePageController>(SaveId, nameof(Save)),
            FormFields.Choice(
                "id",
                "Driver",
                [
                    (string.Empty, "New driver"),
                    .. drivers
                        .Where(driver => !driver.IsSystem)
                        .Select(driver => (driver.Id.ToString(), driver.Name)),
                ]
            ),
            FormFields.Text("name", "Name"),
            FormFields.Choice("type", "Type", writes.Types().Select(type => (type, type))),
            FormFields.Text("config", "Settings (JSON)"),
            FormFields.Text("access_key", "Access key"),
            FormFields.Text("secret_key", "Secret key")
        );
    }

    [HttpPost("save")]
    public async Task<WriteAnswer> Save([FromBody] DriverForm form)
    {
        if (!ClientInfo.Account.Can(MediaPermissionKeys.DriversManage))
            throw new ServerError(ProblemCatalogue.Auth.Forbidden, "Not allowed to do this");

        WriteResult<DriverView> result = await (
            form.IsNew switch
            {
                true => writes.Create(form.ToInput(), Aborted),
                false => writes.Update(RowKeys.UlidOf(form.Id!), form.ToInput(), Aborted),
            }
        );

        result.OrThrow();
        return await Changed(Words.Verbatim(result.Message));
    }
}
