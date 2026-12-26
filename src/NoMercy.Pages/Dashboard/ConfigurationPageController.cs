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
[Page("pages/dashboard/configuration", Title = "nav.configuration")]
public class ConfigurationPageController(IConfigurationWrites writes) : DashboardPage
{
    public const string SaveId = "save-configuration";

    private static readonly (string Value, Text Label)[] Channels =
    [
        ("stable", "dashboard.configuration.channel_stable"),
        ("beta", "dashboard.configuration.channel_beta"),
        ("nightly", "dashboard.configuration.channel_nightly"),
    ];

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<Configuration>]
    public async Task<NMContainer> Settings()
    {
        ServerSettings now = await writes.Read(Aborted);

        return FormFields.Form(
            "dashboard.configuration.title",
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
        return await Tell(Change.Of<Configuration>(), "dashboard.configuration.saved");
    }

    private static IComponent[] IdentityFields(ServerSettings now) =>
        [
            FormFields.Text(
                "name",
                "dashboard.configuration.server_name",
                now.Name ?? string.Empty
            ),
            FormFields.Number(
                "internal_port",
                "dashboard.configuration.internal_port",
                now.InternalPort ?? 0
            ),
            FormFields.Number(
                "external_port",
                "dashboard.configuration.external_port",
                now.ExternalPort ?? 0
            ),
            FormFields.Toggle("swagger", "dashboard.configuration.swagger", now.Swagger ?? false),
            FormFields.Toggle(
                "allow_adult_content",
                "dashboard.configuration.allow_adult",
                now.AllowAdultContent ?? false
            ),
            FormFields.Toggle(
                "use_synthesized_dns",
                "dashboard.configuration.synthesized_dns",
                now.UseSynthesizedDns ?? false
            ),
            FormFields.Choice(
                "update_channel",
                "dashboard.configuration.update_channel",
                Channels,
                now.UpdateChannel ?? Channels[0].Value
            ),
        ];

    private static IComponent[] WorkerFields(ServerSettings now) =>
        [
            FormFields.Number(
                "library_workers",
                "dashboard.configuration.library_workers",
                now.LibraryWorkers ?? 0
            ),
            FormFields.Number(
                "import_workers",
                "dashboard.configuration.import_workers",
                now.ImportWorkers ?? 0
            ),
            FormFields.Number(
                "extras_workers",
                "dashboard.configuration.extras_workers",
                now.ExtrasWorkers ?? 0
            ),
            FormFields.Number(
                "encoder_workers",
                "dashboard.configuration.encoder_workers",
                now.EncoderWorkers ?? 0
            ),
            FormFields.Number(
                "cron_workers",
                "dashboard.configuration.cron_workers",
                now.CronWorkers ?? 0
            ),
            FormFields.Number(
                "image_workers",
                "dashboard.configuration.image_workers",
                now.ImageWorkers ?? 0
            ),
            FormFields.Number(
                "file_workers",
                "dashboard.configuration.file_workers",
                now.FileWorkers ?? 0
            ),
            FormFields.Number(
                "music_workers",
                "dashboard.configuration.music_workers",
                now.MusicWorkers ?? 0
            ),
        ];
}
