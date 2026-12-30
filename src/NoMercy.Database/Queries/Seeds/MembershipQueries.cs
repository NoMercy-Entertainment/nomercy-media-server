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

namespace NoMercy.Database.Queries.Seeds;

public static class MembershipQueries
{
    public static Task<Guid?> OwnerIdAsync(
        MediaContext context,
        CancellationToken cancellationToken
    ) =>
        context
            .Users.Where(user => user.Owner)
            .Select(user => (Guid?)user.Id)
            .FirstOrDefaultAsync(cancellationToken);

    public static Task<HashSet<Guid>> IdsAsync(
        MediaContext context,
        CancellationToken cancellationToken
    ) => context.Users.AsNoTracking().Select(user => user.Id).ToHashSetAsync(cancellationToken);

    public static Task StoreUsersAsync(
        MediaContext context,
        IEnumerable<User> incomingUsers,
        CancellationToken cancellationToken
    ) =>
        context
            .Users.UpsertRange(incomingUsers)
            .On(user => new { user.Id })
            .WhenMatched(
                (existing, incoming) =>
                    new()
                    {
                        Id = incoming.Id,
                        Email = incoming.Email,
                        Name = incoming.Name,
                        Allowed = incoming.Allowed,
                        Manage = existing.Manage,
                        AudioTranscoding = existing.AudioTranscoding,
                        NoTranscoding = existing.NoTranscoding,
                        VideoTranscoding = existing.VideoTranscoding,
                        Owner = incoming.Owner,
                    }
            )
            .RunAsync(cancellationToken);

    public static Task<List<User>> AllowedMembersAsync(
        MediaContext context,
        CancellationToken cancellationToken
    ) => context.Users.Where(user => user.Allowed && !user.Owner).ToListAsync(cancellationToken);

    public static Task LinkUsersAsync(
        MediaContext context,
        IEnumerable<LibraryUser> libraryUsers,
        CancellationToken cancellationToken
    ) =>
        context
            .LibraryUser.UpsertRange(libraryUsers)
            .On(row => new { row.LibraryId, row.UserId })
            .WhenMatched(
                (stored, incoming) =>
                    new() { LibraryId = incoming.LibraryId, UserId = incoming.UserId }
            )
            .RunAsync(cancellationToken);

    public static Task<User?> OwnerAsync(MediaContext context) =>
        context.Users.FirstOrDefaultAsync(user => user.Owner);

    public static Task<List<Ulid>> AssignedAsync(MediaContext context) =>
        context.LibraryUser.Select(link => link.LibraryId).Distinct().ToListAsync();

    public static Task<List<Library>> UnassignedAsync(
        MediaContext context,
        List<Ulid> assignedLibraryIds
    ) => context.Libraries.Where(library => !assignedLibraryIds.Contains(library.Id)).ToListAsync();

    public static void Assign(MediaContext context, Ulid libraryId, Guid ownerId) =>
        context.LibraryUser.Add(new(libraryId, ownerId));
}
