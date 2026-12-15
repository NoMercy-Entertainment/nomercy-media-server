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

using Newtonsoft.Json.Linq;

namespace NoMercy.Pages.Dashboard.Actions;

/// <summary>A storage driver as the dashboard shows it. The credential reference never leaves the server.</summary>
public sealed record DriverView(
    Ulid Id,
    string Name,
    string Type,
    JObject? Config,
    bool CredentialsConfigured,
    bool IsSystem,
    int FolderCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt
);

/// <summary>The access key and the secret of a driver, as typed.</summary>
public sealed record DriverSecret(string AccessKey, string SecretKey);

/// <summary>What a create or an edit carries. A null part is left as it is; a blank secret keeps the stored one.</summary>
public sealed record DriverInput(string? Name, string? Type, JObject? Config, DriverSecret? Secret);

/// <summary>The storage driver writes of the dashboard, with the code the old driver routes use.</summary>
public interface IDriverWrites
{
    Task<IReadOnlyList<DriverView>> List(CancellationToken ct);

    /// <summary>The driver types a user may create.</summary>
    IReadOnlyList<string> Types();

    /// <summary>One driver, or null when it does not exist.</summary>
    Task<DriverView?> Find(Ulid id, CancellationToken ct);

    Task<WriteResult<DriverView>> Create(DriverInput input, CancellationToken ct);

    Task<WriteResult<DriverView>> Update(Ulid id, DriverInput input, CancellationToken ct);

    /// <summary>Writes only the access key and the secret of a driver.</summary>
    Task<WriteResult<DriverView>> UpdateCredentials(Ulid id, DriverSecret secret, CancellationToken ct);

    /// <summary>Removes a driver that no library folder uses. The built-in system driver stays.</summary>
    Task<WriteResult<bool>> Delete(Ulid id, CancellationToken ct);
}
