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
using Newtonsoft.Json;
using NoMercy.Database.Models.Libraries;

namespace NoMercy.Database.Queries.Dashboard;

/// <summary>One switch of one user: the permission name the write takes and whether it is on.</summary>
public sealed record PermissionRow(Guid UserId, string Permission, string Label, bool On);

internal sealed record LibraryNameRow(Ulid Id, string Title);

/// <summary>One folder of a library and the driver that holds it.</summary>
public sealed record LibraryFolderRow(Ulid Id, string Path, Ulid DriverId, string Driver);

/// <summary>A folder with the library that reads it, for a form that picks a folder from every library.</summary>
public sealed record FolderChoiceRow(Ulid Id, string Path, string Library);

/// <summary>One title the scan proposed for an inbox item.</summary>
public sealed record InboxCandidateRow(
    string Provider,
    string ExternalId,
    string Title,
    int? Year,
    double Score
);

/// <summary>The rows of the pages that show one user, one device or one library.</summary>
public sealed class AdminDetailQueries(IDbContextFactory<MediaContext> contextFactory)
{
    public const string LibraryPrefix = "library:";

    /// <summary>The switches of one user, then one switch per library. Null when no such user exists.</summary>
    public async Task<List<PermissionRow>?> UserPermissions(Guid userId, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        Models.Users.User? user = await context
            .Users.AsNoTracking()
            .Include(found => found.LibraryUser)
            .FirstOrDefaultAsync(found => found.Id == userId, ct);

        if (user is null)
            return null;

        List<PermissionRow> rows = Switches(user);
        rows.AddRange(await LibrarySwitches(context, user, ct));
        return rows;
    }

    private static List<PermissionRow> Switches(Models.Users.User user) =>
        [
            new(user.Id, "allowed", "Allowed", user.Allowed),
            new(user.Id, "optical_access", "Optical drive access", user.OpticalAccess),
            new(user.Id, "audio_transcoding", "Audio transcoding", user.AudioTranscoding),
            new(user.Id, "video_transcoding", "Video transcoding", user.VideoTranscoding),
            new(user.Id, "no_transcoding", "No transcoding", user.NoTranscoding),
            new(user.Id, "manage", "Manager", user.Manage),
        ];

    private static async Task<List<PermissionRow>> LibrarySwitches(
        MediaContext context,
        Models.Users.User user,
        CancellationToken ct
    )
    {
        List<LibraryNameRow> libraries = await context
            .Libraries.AsNoTracking()
            .OrderBy(library => library.Order)
            .ThenBy(library => library.Title)
            .Select(library => new LibraryNameRow(library.Id, library.Title))
            .ToListAsync(ct);

        return
        [
            .. libraries.Select(library => new PermissionRow(
                user.Id,
                LibraryPrefix + library.Id,
                library.Title,
                user.LibraryUser.Any(member => member.LibraryId == library.Id)
            )),
        ];
    }

    /// <summary>One inbox item as the inbox list shows it, or null when none has that id.</summary>
    public async Task<InboxRow?> InboxItem(Ulid itemId, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await AdminQueries
            .InboxRows(context.InboxItems.AsNoTracking().Where(item => item.Id == itemId))
            .FirstOrDefaultAsync(ct);
    }

    /// <summary>The titles the scan proposed for one inbox item; none when the item does not exist.</summary>
    public async Task<List<InboxCandidateRow>> InboxCandidates(Ulid itemId, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        // The candidates are stored as one text column, so they are read as the model reads them.
        string? json = await context
            .InboxItems.AsNoTracking()
            .Where(item => item.Id == itemId)
            .Select(item => item.CandidatesJson)
            .FirstOrDefaultAsync(ct);

        return json switch
        {
            null => [],
            _ =>
            [
                .. (JsonConvert.DeserializeObject<CandidateMatch[]>(json) ?? []).Select(
                    candidate => new InboxCandidateRow(
                        candidate.Provider,
                        candidate.ExternalId,
                        candidate.Title,
                        candidate.Year,
                        candidate.Score
                    )
                ),
            ],
        };
    }

    public async Task<DeviceRow?> Device(Ulid deviceId, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await AdminQueries
            .Rows(context.Devices.AsNoTracking().Where(device => device.Id == deviceId))
            .FirstOrDefaultAsync(ct);
    }

    /// <summary>The device a client announced itself as (its own id text), or null when none has that id.</summary>
    public async Task<DeviceRow?> DeviceByClientId(string clientId, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await AdminQueries
            .Rows(context.Devices.AsNoTracking().Where(device => device.DeviceId == clientId))
            .FirstOrDefaultAsync(ct);
    }

    /// <summary>Every folder of every library, by library title then path.</summary>
    public async Task<List<FolderChoiceRow>> AllFolders(CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context
            .FolderLibrary.AsNoTracking()
            .OrderBy(link => link.Library.Title)
            .ThenBy(link => link.Folder.Path)
            .Select(link => new FolderChoiceRow(
                link.Folder.Id,
                link.Folder.Path,
                link.Library.Title
            ))
            .ToListAsync(ct);
    }

    /// <summary>The folders of one library; empty when the library has none or does not exist.</summary>
    public async Task<List<LibraryFolderRow>> LibraryFolders(Ulid libraryId, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context
            .FolderLibrary.AsNoTracking()
            .Where(link => link.LibraryId == libraryId)
            .Select(link => new LibraryFolderRow(
                link.Folder.Id,
                link.Folder.Path,
                link.Folder.DriverId,
                context
                    .Drivers.AsNoTracking()
                    .Where(driver => driver.Id == link.Folder.DriverId)
                    .Select(driver => driver.Name)
                    .FirstOrDefault()
                    ?? string.Empty
            ))
            .ToListAsync(ct);
    }
}
