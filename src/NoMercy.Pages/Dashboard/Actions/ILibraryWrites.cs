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

/// <summary>The jobs of the libraries table, started with the code the old libraries routes use. Each answers false when no such library exists.</summary>
public interface ILibraryWrites
{
    Task<bool> Rescan(Ulid libraryId, CancellationToken ct);

    Task<bool> Refresh(Ulid libraryId, CancellationToken ct);

    Task<bool> ScanNew(Ulid libraryId, CancellationToken ct);

    /// <summary>False when no such library exists.</summary>
    Task<bool> SetOrder(Ulid libraryId, int order, CancellationToken ct);
}
