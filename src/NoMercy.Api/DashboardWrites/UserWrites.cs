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

using NoMercy.Api.DTOs.Dashboard;
using NoMercy.Authorization;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Users;
using NoMercy.Database.Queries.Users;
using NoMercy.Events;
using NoMercy.Events.Users;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Problems;

namespace NoMercy.Api.DashboardWrites;

/// <summary>The permission write the dashboard runs; the old permissions route calls <see cref="Update"/>.</summary>
public sealed class UserWrites(
    UserQueries userRepository,
    UserEdits userEdits,
    IEventBus eventBus,
    IUserCache userCache
) : IUserWrites
{
    private const string LibraryPrefix = "library:";

    public async Task<WriteResult<string>> Create(
        Guid actingUserId,
        NewUser user,
        CancellationToken ct
    )
    {
        User? acting = await userRepository.GetByIdAsync(actingUserId);

        if (acting is null || acting.Owner is false)
            return Refused(WriteStatus.NotFound, "You do not have permission to create a user");

        if (await userRepository.ExistsAsync(user.Id))
            return Refused(WriteStatus.Unprocessable, "User already exists");

        await userEdits.AddAsync(Built(user));
        User? created = await userRepository.GetByIdWithLibrariesAfterAddAsync(user.Id);

        if (created is null)
            return Refused(
                WriteStatus.Unprocessable,
                "User was created but could not be retrieved"
            );

        UserCache.Current.AddUser(created);
        return WriteResult<string>.Done(created.Name, "User {0} created successfully");
    }

    private static WriteResult<string> Refused(WriteStatus status, string message) =>
        WriteResult<string>.Refused(status, message);

    private static User Built(NewUser user) =>
        new()
        {
            Id = user.Id,
            Email = user.Email,
            Name = user.Name,
            Allowed = user.Allowed,
            AudioTranscoding = user.AudioTranscoding,
            VideoTranscoding = user.VideoTranscoding,
            NoTranscoding = user.NoTranscoding,
            Manage = user.Manage,
            Owner = user.Owner,
            LibraryUser =
            [
                .. user.Libraries.Select(libraryId => new LibraryUser
                {
                    LibraryId = libraryId,
                    UserId = user.Id,
                }),
            ],
        };

    public async Task<PermissionOutcome> SetPermission(
        Guid userId,
        PermissionActor actor,
        string permission,
        bool on,
        CancellationToken ct
    )
    {
        if (actor.UserId == userId)
            return PermissionOutcome.OwnPermissions;

        User? existing = await userRepository.GetByIdWithLibrariesAsync(userId);

        if (existing is null)
            return PermissionOutcome.NotFound;

        return await Update(userId, actor, Changed(new(existing), permission, on));
    }

    public async Task<PermissionOutcome> Update(
        Guid id,
        PermissionActor actor,
        UserPermissionRequest request
    )
    {
        if (actor.UserId == id)
            return PermissionOutcome.OwnPermissions;

        User? existing = await userRepository.GetByIdWithLibrariesAsync(id);

        if (existing is null)
            return PermissionOutcome.NotFound;

        if (existing.Owner || (existing.Manage && !actor.MayManageModerators))
            return PermissionOutcome.NotYours;

        await userEdits.UpdatePermissionsAsync(
            targetUserId: id,
            actingUserId: actor.UserId,
            allowed: request.Allowed,
            opticalAccess: request.OpticalAccess,
            audioTranscoding: request.AudioTranscoding,
            videoTranscoding: request.VideoTranscoding,
            noTranscoding: request.NoTranscoding,
            manage: ManageOf(actor, request),
            libraryIds: request.LibraryIds(),
            allLibraries: request.ResolveAllLibraries()
        );

        await Publish(id, actor.UserId);
        return PermissionOutcome.Changed;
    }

    private async Task Publish(Guid id, Guid changedBy)
    {
        User? updated = await userRepository.GetByIdWithLibrariesAsync(id);

        if (updated is not null)
            userCache.UpdateUser(updated);

        await eventBus.PublishAsync(
            new UserPermissionsChangedEvent { UserId = id, ChangedBy = changedBy }
        );
    }

    private static UserPermissionRequest Changed(
        UserPermissionRequest request,
        string permission,
        bool on
    ) =>
        permission switch
        {
            "allowed" => request with { Allowed = on },
            "optical_access" => request with { OpticalAccess = on },
            "audio_transcoding" => request with { AudioTranscoding = on },
            "video_transcoding" => request with { VideoTranscoding = on },
            "no_transcoding" => request with { NoTranscoding = on },
            "manage" => request with { Manage = on },
            _ when permission.StartsWith(LibraryPrefix, StringComparison.Ordinal) => WithLibrary(
                request,
                RowKeys.UlidOf(permission[LibraryPrefix.Length..]),
                on
            ),
            _ => throw new ServerError(ProblemCatalogue.Request.Invalid, "Unknown permission"),
        };

    private static UserPermissionRequest WithLibrary(
        UserPermissionRequest request,
        Ulid library,
        bool on
    )
    {
        List<Ulid> others = [.. (request.Libraries ?? []).Where(id => id != library)];

        if (!on)
            return request with { Libraries = [.. others], AllLibraries = false };

        return request with
        {
            Libraries = [.. others, library],
        };
    }

    private static bool? ManageOf(PermissionActor actor, UserPermissionRequest request)
    {
        if (actor.MayManageModerators)
            return request.Manage;

        return null;
    }
}
