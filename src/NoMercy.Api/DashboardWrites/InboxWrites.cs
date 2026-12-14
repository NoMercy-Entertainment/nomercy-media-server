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

using NoMercy.Data.Repositories;
using NoMercy.Database.Models.Libraries;
using NoMercy.Events;
using NoMercy.Events.Inbox;
using NoMercy.Pages.Dashboard.Actions;

namespace NoMercy.Api.DashboardWrites;

/// <summary>The inbox write the dashboard runs; the old dismiss route runs the same steps.</summary>
public sealed class InboxWrites(IInboxRepository inboxRepository, IEventBus eventBus) : IInboxWrites
{
    public async Task<bool> Dismiss(Ulid itemId, CancellationToken ct)
    {
        InboxItem? item = await inboxRepository.GetTrackedByIdAsync(itemId, ct);

        if (item is null)
            return false;

        await inboxRepository.DismissAsync(item, ct);
        await eventBus.PublishAsync(
            new InboxItemUpdatedEvent { Id = item.Id.ToString(), Status = item.Status }
        );

        return true;
    }
}
