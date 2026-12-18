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

using NoMercy.Database.Queries.Users;
using NoMercy.Events;
using NoMercy.Events.Media;
using NoMercy.Networking.Messaging;
using NoMercy.Pages.Dashboard.Actions;

namespace NoMercy.Api.DashboardWrites;

/// <summary>The notification writes the dashboard runs; the old notification routes call them and keep their words.</summary>
public sealed class NotificationWrites(
    UserQueries userRepository,
    IEventBus eventBus,
    ConnectedClients connectedClients
) : INotificationWrites
{
    private const string DefaultType = "info";
    private const string Hub = "videoHub";

    public async Task<WriteResult<NotificationSent>> Broadcast(
        NewNotification notification,
        CancellationToken ct
    )
    {
        if (Missing(notification) is { } missing)
            return missing;

        string type = TypeOf(notification);
        int notified = await userRepository.CountAllowedAsync();
        await Publish(notification, type, userId: null);
        return Sent(notification, type, notified, null);
    }

    public async Task<WriteResult<NotificationSent>> Send(
        NewNotification notification,
        CancellationToken ct
    )
    {
        if (notification.UserId is not { } userId || userId == Guid.Empty)
            return Refused(WriteStatus.BadRequest, "user_id is required.");

        if (Missing(notification) is { } missing)
            return missing;

        if (await userRepository.GetByIdAsync(userId) is null)
            return Refused(WriteStatus.NotFound, "User not found.");

        string type = TypeOf(notification);
        bool connected = connectedClients.IsReachable(userId, Hub);
        await Publish(notification, type, userId);
        return Sent(notification, type, null, connected);
    }

    private static WriteResult<NotificationSent>? Missing(NewNotification notification)
    {
        if (string.IsNullOrWhiteSpace(notification.Title))
            return Refused(WriteStatus.BadRequest, "title is required.");

        return string.IsNullOrWhiteSpace(notification.Body) switch
        {
            true => Refused(WriteStatus.BadRequest, "body is required."),
            false => null,
        };
    }

    private static WriteResult<NotificationSent> Refused(WriteStatus status, string message) =>
        WriteResult<NotificationSent>.Refused(status, message);

    private static string TypeOf(NewNotification notification) =>
        string.IsNullOrWhiteSpace(notification.Type) switch
        {
            true => DefaultType,
            false => notification.Type,
        };

    private Task Publish(NewNotification notification, string type, Guid? userId) =>
        eventBus.PublishAsync(
            new UserNotifiedEvent
            {
                Title = notification.Title!,
                Message = notification.Body!,
                Type = type,
                UserId = userId,
                Route = userId switch
                {
                    null => null,
                    _ => notification.Route,
                },
            }
        );

    private static WriteResult<NotificationSent> Sent(
        NewNotification notification,
        string type,
        int? notified,
        bool? connected
    ) =>
        WriteResult<NotificationSent>.Done(
            new(notification.Title!, notification.Body!, type, notified, connected),
            "Notification sent"
        );
}
