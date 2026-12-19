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
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Users;

namespace NoMercy.Database.Queries.Dashboard;

/// <summary>One device of the devices table; the page adds whether it is online.</summary>
public sealed record DeviceRow(
    Ulid Id,
    string Name,
    string? CustomName,
    string Type,
    string Os,
    string Browser,
    string Version,
    string Ip,
    int ActivityCount,
    DateTime CreatedAt
);

public sealed record UserRow(
    Guid Id,
    string Name,
    string Email,
    bool Owner,
    bool Manage,
    bool Allowed,
    bool AllLibraries,
    int LibraryCount,
    DateTime CreatedAt
);

public sealed record InboxRow(
    Ulid Id,
    string SourcePath,
    string DetectedType,
    string Confidence,
    string Status,
    string? Error,
    DateTime CreatedAt,
    DateTime UpdatedAt
);

public sealed record LibraryRow(
    Ulid Id,
    string Title,
    string Type,
    int? Order,
    int AutoRefreshInterval,
    bool Realtime,
    bool AutoEncodeOnScan,
    int FolderCount,
    DateTime? CreatedAt,
    DateTime? UpdatedAt
);

public sealed record SpecialRow(
    Ulid Id,
    string Title,
    int Order,
    string? Creator,
    DateTime CreatedAt
);

/// <summary>The rows of the dashboard tables that list what an owner manages, newest or in the order the old page showed.</summary>
public sealed class AdminQueries(IDbContextFactory<MediaContext> contextFactory)
{
    /// <summary>The devices that kept their fingerprint, the ones the old devices page listed.</summary>
    public async Task<List<DeviceRow>> ListedDevices(CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await Rows(
                context.Devices.AsNoTracking().Where(device => device.Fingerprint != null)
            )
            .ToListAsync(ct);
    }

    internal static IQueryable<DeviceRow> Rows(IQueryable<Device> devices) =>
        devices.Select(device => new DeviceRow(
            device.Id,
            device.Name,
            device.CustomName,
            device.Type,
            device.Os,
            device.Browser,
            device.Version,
            device.Ip,
            device.ActivityLogs.Count,
            device.CreatedAt
        ));

    /// <summary>Every device, listed or not: the set the old "remove offline" action works on.</summary>
    public async Task<List<DeviceRow>> AllDevices(CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await Rows(context.Devices.AsNoTracking()).ToListAsync(ct);
    }

    public async Task<List<UserRow>> Users(CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context
            .Users.AsNoTracking()
            .Select(user => new UserRow(
                user.Id,
                user.Name,
                user.Email,
                user.Owner,
                user.Manage,
                user.Allowed,
                user.AllLibraries,
                user.LibraryUser.Count,
                user.CreatedAt
            ))
            .ToListAsync(ct);
    }

    /// <summary>The inbox items, newest first; a status keeps only the items in that state.</summary>
    public async Task<List<InboxRow>> Inbox(string? status, int limit, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        IQueryable<InboxItem> items = context.InboxItems.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(status))
            items = items.Where(item => item.Status == status);

        return await InboxRows(
                items
                    .OrderByDescending(item => item.CreatedAt)
                    .ThenByDescending(item => item.Id)
                    .Take(limit)
            )
            .ToListAsync(ct);
    }

    /// <summary>The inbox list columns of the items, for the list and for the page of one item.</summary>
    internal static IQueryable<InboxRow> InboxRows(IQueryable<InboxItem> items) =>
        items.Select(item => new InboxRow(
            item.Id,
            item.SourcePath,
            item.DetectedType,
            item.Confidence,
            item.Status,
            item.Error,
            item.CreatedAt,
            item.UpdatedAt
        ));

    /// <summary>Whether setup is done: the server holds a library, a folder and an encoding preset.</summary>
    public async Task<bool> HasCompletedSetup(CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context.Libraries.AnyAsync(ct)
            && await context.Folders.AnyAsync(ct)
            && await context.EncodingPresets.AnyAsync(ct);
    }

    /// <summary>The libraries the user is a member of, in the order the old page listed them.</summary>
    public async Task<List<LibraryRow>> Libraries(Guid userId, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context
            .Libraries.AsNoTracking()
            .Where(library => library.LibraryUsers.Any(member => member.UserId == userId))
            .OrderBy(library => library.Order)
            .ThenBy(library => library.Title)
            .Select(library => new LibraryRow(
                library.Id,
                library.Title,
                library.Type,
                library.Order,
                library.AutoRefreshInterval,
                library.Realtime,
                library.AutoEncodeOnScan,
                library.FolderLibraries.Count,
                library.CreatedAt,
                library.UpdatedAt
            ))
            .ToListAsync(ct);
    }

    public async Task<List<SpecialRow>> Specials(CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context
            .Specials.AsNoTracking()
            .OrderBy(special => special.Order)
            .ThenBy(special => special.TitleSort)
            .ThenBy(special => special.Id)
            .Select(special => new SpecialRow(
                special.Id,
                special.Title ?? string.Empty,
                special.Order,
                special.Creator,
                special.CreatedAt
            ))
            .ToListAsync(ct);
    }
}
