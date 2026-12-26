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
using NoMercy.Pages.Media;
using NoMercy.Rune;

namespace NoMercy.Pages.Dashboard.Admin;

/// <summary>What the notification form sends: the words, and the user they go to, or nobody for everyone.</summary>
public sealed record NotificationForm
{
    public const string Everyone = "";

    [JsonProperty("user_id")]
    public string? UserId { get; init; }

    [JsonProperty("title")]
    public string? Title { get; init; }

    [JsonProperty("body")]
    public string? Body { get; init; }

    [JsonProperty("type")]
    public string? Type { get; init; }

    [JsonProperty("route")]
    public string? Route { get; init; }

    public bool ForEveryone => string.IsNullOrWhiteSpace(UserId);

    public NewNotification ToNewNotification() =>
        new(
            ForEveryone switch
            {
                true => null,
                false => RowKeys.GuidOf(UserId!),
            },
            Title,
            Body,
            Type,
            string.IsNullOrWhiteSpace(Route) switch
            {
                true => null,
                false => Route,
            }
        );
}

/// <summary>The notice form of the server: one message to every user, or to one. Only a caller who may send notices reads it.</summary>
[Authorize(Policy = MediaPermissionKeys.NotificationsSend)]
[Tags("Dashboard Notifications")]
[Page("pages/dashboard/notifications", Title = "nav.notifications")]
public class NotificationsPageController(AdminQueries queries, INotificationWrites writes)
    : MediaPage
{
    public const string SendId = "send-notification";

    private static readonly (string Value, Text Label)[] Types =
    [
        ("info", "dashboard.notifications.type_info"),
        ("warning", "dashboard.notifications.type_warning"),
        ("success", "dashboard.notifications.type_success"),
        ("error", "common.error"),
    ];

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad)]
    public async Task<NMContainer?> Compose() =>
        FormFields.Form(
            "dashboard.notifications.send",
            UiActions.Request<NotificationsPageController>(SendId, nameof(Send)),
            FormFields.Choice(
                "user_id",
                "dashboard.notifications.send_to",
                [
                    (NotificationForm.Everyone, "dashboard.notifications.everyone"),
                    .. await Recipients(),
                ]
            ),
            FormFields.Text("title", "common.title"),
            FormFields.Text("body", "common.message"),
            FormFields.Choice("type", "common.type", Types, Types[0].Value),
            FormFields.Text("route", "dashboard.notifications.open_in_app")
        );

    private async Task<IEnumerable<(string Value, Text Label)>> Recipients() =>
        (await queries.Users(Aborted)).Select(user =>
            (user.Id.ToString(), Words.Verbatim(user.Name))
        );

    [HttpPost("send")]
    public async Task<WriteAnswer> Send([FromBody] NotificationForm form)
    {
        NewNotification notification = form.ToNewNotification();
        WriteResult<NotificationSent> result = await (
            form.ForEveryone switch
            {
                true => writes.Broadcast(notification, Aborted),
                false => writes.Send(notification, Aborted),
            }
        );

        result.OrThrow();
        return new() { Message = Words.Verbatim(result.Message) };
    }
}
