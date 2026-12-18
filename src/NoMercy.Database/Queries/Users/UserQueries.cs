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
using NoMercy.Database.Models.Users;

namespace NoMercy.Database.Queries.Users;

/// <summary>Reads of the users of this server and their library grants.</summary>
public sealed class UserQueries(IDbContextFactory<MediaContext> contextFactory)
{
    public async Task<List<User>> GetAllWithLibrariesAsync()
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();
        return await context
            .Users.AsNoTracking()
            .Include(user => user.LibraryUser)
                .ThenInclude(libraryUser => libraryUser.Library)
            .ToListAsync();
    }

    public async Task<User?> GetByIdAsync(Guid userId)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();
        return await context.Users.AsNoTracking().FirstOrDefaultAsync(user => user.Id == userId);
    }

    public async Task<User?> GetByIdWithLibrariesAsync(Guid userId)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();
        return await context
            .Users.AsNoTracking()
            .Include(user => user.LibraryUser)
                .ThenInclude(libraryUser => libraryUser.Library)
            .FirstOrDefaultAsync(user => user.Id == userId);
    }

    public async Task<User?> GetByIdWithNotificationsAsync(Guid userId)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();
        return await context
            .Users.AsNoTracking()
            .Where(user => user.Id == userId)
            .Include(user => user.LibraryUser)
            .Include(user => user.NotificationUser)
                .ThenInclude(notificationUser => notificationUser.Notification)
            .FirstOrDefaultAsync(user => user.Id == userId);
    }

    public async Task<bool> ExistsAsync(Guid userId)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();
        return await context.Users.AnyAsync(user => user.Id == userId);
    }

    public async Task<User?> GetByIdWithLibrariesAfterAddAsync(Guid userId)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();
        return await context
            .Users.Include(user => user.LibraryUser)
            .FirstOrDefaultAsync(user => user.Id == userId);
    }

    public async Task<int> CountAllowedAsync(CancellationToken ct = default)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        return await context
            .Users.AsNoTracking()
            .CountAsync(user => user.Allowed || user.Owner, ct);
    }
}
