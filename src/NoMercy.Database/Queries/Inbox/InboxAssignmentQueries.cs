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

namespace NoMercy.Database.Queries.Inbox;

public static class InboxAssignmentQueries
{
    public static Task<InboxItem?> FindTrackedAsync(
        MediaContext context,
        Ulid itemId,
        CancellationToken ct
    ) => context.InboxItems.FirstOrDefaultAsync(row => row.Id == itemId, ct);
}
