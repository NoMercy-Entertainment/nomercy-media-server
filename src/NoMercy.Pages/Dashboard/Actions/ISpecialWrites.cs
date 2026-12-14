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

/// <summary>The writes of the specials table, with the code the old specials routes use.</summary>
public interface ISpecialWrites
{
    /// <summary>False when no such special exists.</summary>
    Task<bool> Delete(Ulid specialId, CancellationToken ct);

    /// <summary>False when no such special exists.</summary>
    Task<bool> Rescan(Ulid specialId, CancellationToken ct);

    /// <summary>False when no such special exists.</summary>
    Task<bool> SetOrder(Ulid specialId, int order, CancellationToken ct);
}
