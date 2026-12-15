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

namespace NoMercy.Pages.Dashboard.Actions;

/// <summary>What the notification form holds. A blank type takes the default; no user means everyone.</summary>
public sealed record NewNotification(
    Guid? UserId,
    string? Title,
    string? Body,
    string? Type,
    string? Route
);

/// <summary>What a sent notification reached: the type it went out with and how many or whether a socket was open.</summary>
public sealed record NotificationSent(string Title, string Body, string Type, int? NotifiedUsers, bool? Connected);

/// <summary>The notification writes of the dashboard, with the code the old notification routes use.</summary>
public interface INotificationWrites
{
    /// <summary>One notice to every allowed user.</summary>
    Task<WriteResult<NotificationSent>> Broadcast(NewNotification notification, CancellationToken ct);

    /// <summary>One notice to one user; not found when the user does not exist.</summary>
    Task<WriteResult<NotificationSent>> Send(NewNotification notification, CancellationToken ct);
}
