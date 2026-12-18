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
using Microsoft.EntityFrameworkCore.Infrastructure;
using NoMercy.Database;

namespace NoMercy.Tests.Repositories.Infrastructure;

/// <summary>Hands a new context on the database of an existing context, as a query class expects.</summary>
public static class SameDatabase
{
    public static IDbContextFactory<MediaContext> As(MediaContext context) =>
        new TestDbContextFactory(
            (DbContextOptions<MediaContext>)context.GetService<IDbContextOptions>()
        );
}
