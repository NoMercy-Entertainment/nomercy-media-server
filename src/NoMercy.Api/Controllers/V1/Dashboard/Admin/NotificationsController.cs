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

using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NoMercy.Api.DTOs.Common;
using NoMercy.Api.DTOs.Dashboard;
using NoMercy.Authorization;
using NoMercy.Pages.Dashboard.Actions;

namespace NoMercy.Api.Controllers.V1.Dashboard.Admin;

// -----------------------------------------------------------------------------
// POST /api/v1/dashboard/notifications/broadcast
// Server owner/moderator sends a one-off message to every user allowed on the
// server. Delivery reuses the existing UserNotifiedEvent -> SignalR "Notify"
// pipeline (SignalRNotificationEventHandler) that every other server-wide
// notice (e.g. RefreshLibrary) already relies on — no new table, no new hub
// method. Reach is therefore real-time only: users without a live connection
// at broadcast time do not receive it retroactively.
//
// POST /api/v1/dashboard/notifications/send
// Same event, scoped to a single user via UserNotifiedEvent.UserId, from where
// NotificationDispatcher picks one transport: the live socket when the user has
// one on the target hub, an encrypted push relayed by nomercy.tv when they do
// not. The "connected" flag reports which of the two it will be, and reads the
// same ConnectedClients registry the SignalR transport delivers through.
//
// Both routes run the shared INotificationWrites, the code the dashboard notification page runs.
// -----------------------------------------------------------------------------

[ApiController]
[Tags("Dashboard Notifications")]
[ApiVersion(1.0)]
[Authorize(Policy = MediaPermissionKeys.NotificationsSend)]
[Route("api/v{version:apiVersion}/dashboard/notifications", Order = 10)]
public class NotificationsController(INotificationWrites writes) : BaseController
{
    [HttpPost]
    [Route("broadcast")]
    public async Task<IActionResult> Broadcast([FromBody] BroadcastNotificationRequestDto request)
    {
        WriteResult<NotificationSent> result = await writes.Broadcast(
            new(null, request.Title, request.Body, request.Type, null),
            HttpContext.RequestAborted
        );

        return Answer(
            result,
            sent => new BroadcastNotificationResponseDto
            {
                NotifiedUsers = sent.NotifiedUsers ?? 0,
                Title = sent.Title,
                Body = sent.Body,
                Type = sent.Type,
            }
        );
    }

    [HttpPost]
    [Route("send")]
    public async Task<IActionResult> Send([FromBody] SendNotificationRequestDto request)
    {
        WriteResult<NotificationSent> result = await writes.Send(
            new(request.UserId, request.Title, request.Body, request.Type, request.Route),
            HttpContext.RequestAborted
        );

        return Answer(
            result,
            sent => new SendNotificationResponseDto
            {
                UserId = request.UserId,
                Title = sent.Title,
                Body = sent.Body,
                Type = sent.Type,
                Connected = sent.Connected ?? false,
            }
        );
    }

    private IActionResult Answer<T>(WriteResult<NotificationSent> result, Func<NotificationSent, T> response) =>
        result.Status switch
        {
            WriteStatus.Done => Ok(new DataResponseDto<T> { Data = response(result.Data!) }),
            WriteStatus.NotFound => NotFoundResponse(result.Message),
            _ => BadRequestResponse(result.Message),
        };
}
