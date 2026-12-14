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

namespace NoMercy.Pages.Dashboard.Actions;

/// <summary>Who is asking and what they hold, so the write can refuse as the old users route does.</summary>
public sealed record PermissionActor(Guid UserId, bool MayManageModerators);

public enum PermissionOutcome
{
    Changed,
    NotFound,
    OwnPermissions,
    NotYours,
}

/// <summary>What the create form of a user holds: the id comes from the account, the rest the owner sets.</summary>
public sealed record NewUser(
    Guid Id,
    string Email,
    string Name,
    bool Allowed,
    bool AudioTranscoding,
    bool VideoTranscoding,
    bool NoTranscoding,
    bool Manage,
    bool Owner,
    IReadOnlyList<Ulid> Libraries
);

public interface IUserWrites
{
    /// <summary>Adds a user. Only an owner may. The data of a finished write is the name of the user.</summary>
    Task<WriteResult<string>> Create(Guid actingUserId, NewUser user, CancellationToken ct);

    /// <summary>Turns one permission of one user on or off and leaves the others as stored.</summary>
    Task<PermissionOutcome> SetPermission(
        Guid userId,
        PermissionActor actor,
        string permission,
        bool on,
        CancellationToken ct
    );
}
