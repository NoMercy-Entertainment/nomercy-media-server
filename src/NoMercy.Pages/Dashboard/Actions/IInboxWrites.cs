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

/// <summary>The writes of the inbox table, with the code the old inbox routes use.</summary>
public interface IInboxWrites
{
    /// <summary>False when no such item exists.</summary>
    Task<bool> Dismiss(Ulid itemId, CancellationToken ct);
}
