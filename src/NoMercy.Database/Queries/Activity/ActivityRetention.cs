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

namespace NoMercy.Database.Queries.Activity;

public static class ActivityRetention
{
    public static Task<int> DeleteBeforeAsync(
        MediaContext context,
        DateTime cutoff,
        CancellationToken cancellationToken
    ) =>
        context.ActivityLogs.Where(x => x.CreatedAt < cutoff).ExecuteDeleteAsync(cancellationToken);
}
