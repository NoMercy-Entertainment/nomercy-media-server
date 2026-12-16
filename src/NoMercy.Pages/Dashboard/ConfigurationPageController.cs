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
using NoMercy.Authorization;
using NoMercy.Database.Models.Common;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Forms;
using NoMercy.Pages.Dashboard.Tables;
using NoMercy.Rune;

namespace NoMercy.Pages.Dashboard;

/// <summary>The settings of the server: name, ports, worker counts, switches and update channel. Only a caller who configures the server reads and saves them.</summary>
[Authorize(Policy = MediaPermissionKeys.ServerConfigure)]
[Tags("Dashboard Configuration")]
[Page("pages/dashboard/configuration", Title = "Configuration")]
public class ConfigurationPageController(IConfigurationWrites writes) : DashboardPage
{
    public const string SaveId = "save-configuration";

    private static readonly (string Value, string Label)[] Channels =
    [
        ("stable", "Stable"),
        ("beta", "Beta"),
        ("nightly", "Nightly"),
    ];

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<Configuration>]
    public async Task<NMContainer> Settings()
    {
        ServerSettings now = await writes.Read(Aborted);

        return FormFields.Form(
            "Server configuration",
            UiActions.Request<ConfigurationPageController>(SaveId, nameof(Save)),
            [
                .. IdentityFields(now),
                .. WorkerFields(now),
            ]
        );
    }

    [HttpPost("save")]
    public async Task<WriteAnswer> Save([FromBody] ServerSettings settings)
    {
        WriteResult<bool> result = await writes.Save(
            ClientInfo.Account.UserId(),
            settings,
            Aborted
        );
        result.OrThrow();
        return await Tell(Change.Of<Configuration>(), "Configuration saved");
    }

    private static IComponent[] IdentityFields(ServerSettings now) =>
        [
            FormFields.Text("name", "Server name", now.Name ?? string.Empty),
            FormFields.Number("internal_port", "Internal port", now.InternalPort ?? 0),
            FormFields.Number("external_port", "External port", now.ExternalPort ?? 0),
            FormFields.Toggle("swagger", "API documentation (Swagger)", now.Swagger ?? false),
            FormFields.Toggle(
                "allow_adult_content",
                "Allow adult content",
                now.AllowAdultContent ?? false
            ),
            FormFields.Toggle(
                "use_synthesized_dns",
                "Use synthesized DNS",
                now.UseSynthesizedDns ?? false
            ),
            FormFields.Choice(
                "update_channel",
                "Update channel",
                Channels,
                now.UpdateChannel ?? Channels[0].Value
            ),
        ];

    private static IComponent[] WorkerFields(ServerSettings now) =>
        [
            FormFields.Number("library_workers", "Library workers", now.LibraryWorkers ?? 0),
            FormFields.Number("import_workers", "Import workers", now.ImportWorkers ?? 0),
            FormFields.Number("extras_workers", "Extras workers", now.ExtrasWorkers ?? 0),
            FormFields.Number("encoder_workers", "Encoder workers", now.EncoderWorkers ?? 0),
            FormFields.Number("cron_workers", "Cron workers", now.CronWorkers ?? 0),
            FormFields.Number("image_workers", "Image workers", now.ImageWorkers ?? 0),
            FormFields.Number("file_workers", "File workers", now.FileWorkers ?? 0),
            FormFields.Number("music_workers", "Music workers", now.MusicWorkers ?? 0),
        ];
}
