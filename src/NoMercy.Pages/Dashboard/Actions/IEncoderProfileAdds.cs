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

using NoMercy.Encoder.Errors;

namespace NoMercy.Pages.Dashboard.Actions;

/// <summary>What the create form sends, ready for the write.</summary>
public sealed record NewEncoderProfile(
    string? Name,
    string? ProfileJson,
    string? Description,
    string? Author,
    string? Tags,
    Ulid? ParentId
);

/// <summary>The ways to bring a new encoding profile in, with the code the old profile routes use.</summary>
public interface IEncoderProfileAdds
{
    /// <summary>Stores a new profile. The answer carries its id.</summary>
    Task<WriteResult<Ulid>> Create(NewEncoderProfile profile, Guid userId, CancellationToken ct);

    /// <summary>Makes an empty profile that inherits everything from <paramref name="parentId"/>.</summary>
    Task<WriteResult<Ulid>> Clone(Ulid parentId, string? name, string? description, CancellationToken ct);

    /// <summary>Imports a profile from JSON text or from an address. Unsigned profiles need <paramref name="trustUnsigned"/>.</summary>
    Task<WriteResult<Ulid>> Import(string? profileJson, string? url, bool trustUnsigned, Guid userId, CancellationToken ct);

    /// <summary>Checks profile JSON without storing it; every problem comes back as a rule in the envelope.</summary>
    ValidationEnvelope Validate(string? profileJson);
}
