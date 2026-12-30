// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using Microsoft.EntityFrameworkCore;

namespace NoMercy.Database.Queries.Devices;

public static class DeviceNoticeQueries
{
    public static Task<List<DeviceDropNotice>> PendingAsync(MediaContext context, Guid ownerId) =>
        context
            .DeviceDropNotices.AsNoTracking()
            .Where(notice => notice.UserId == ownerId && !notice.Acknowledged)
            .ToListAsync();

    public static Task<int> AcknowledgeAsync(
        MediaContext context,
        Guid ownerId,
        List<Ulid> shown
    ) =>
        context
            .DeviceDropNotices.Where(notice => notice.UserId == ownerId)
            .Where(notice => shown.Contains(notice.Id))
            .ExecuteUpdateAsync(set => set.SetProperty(notice => notice.Acknowledged, true));

    public static Task<bool> HasPendingAsync(MediaContext context, Guid userId) =>
        context.DeviceDropNotices.AnyAsync(notice =>
            notice.UserId == userId && !notice.Acknowledged
        );
}
