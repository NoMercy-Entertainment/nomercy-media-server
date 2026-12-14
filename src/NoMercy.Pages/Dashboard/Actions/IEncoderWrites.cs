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

using NoMercy.Encoder.Profiles;

namespace NoMercy.Pages.Dashboard.Actions;

/// <summary>The writes of the encoding profiles, with the code the old profile routes use.</summary>
public interface IEncoderProfileWrites
{
    /// <summary>Removes a profile a user made and nothing inherits from.</summary>
    Task<WriteResult<bool>> Delete(Ulid id, CancellationToken ct);

    /// <summary>Stores the edited profile; a profile with a parent keeps only what differs from it.</summary>
    Task<WriteResult<bool>> Update(Ulid id, EncodingProfile incoming, string? author, string? tags, CancellationToken ct);
}

/// <summary>The writes of the encoder queue, with the code the old queue routes use.</summary>
public interface IEncodingQueueWrites
{
    /// <summary>Removes a job and stops the encode it ran. False when no such job exists.</summary>
    Task<bool> Cancel(int jobId, CancellationToken ct);

    /// <summary>False when no such job exists.</summary>
    Task<bool> SetPriority(int jobId, int priority, CancellationToken ct);
}
