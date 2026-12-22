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

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace NoMercy.Database.Infrastructure;

public static class AmbientTransaction
{
    /// <returns>
    /// A new transaction, or null when the caller already opened one (it stays the caller's
    /// to commit) or the provider has none (the in-memory one tests use).
    /// </returns>
    public static async Task<IDbContextTransaction?> BeginUnlessOpenAsync(
        this DbContext context,
        CancellationToken ct
    ) =>
        (context.Database.CurrentTransaction is null && context.Database.IsRelational()) switch
        {
            true => await context.Database.BeginTransactionAsync(ct),
            false => null,
        };
}
