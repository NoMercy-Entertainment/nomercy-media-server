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

namespace NoMercy.Api.Controllers.V1.Dashboard.Admin;

/// <summary>
/// A maintenance row described as itself, alongside the media folder it works on.
/// The folder is kept separate from the DTO because it is not part of the
/// contract — it is the key the title and the still are looked up by.
/// </summary>
internal sealed record MaintenanceJob(
    QueueJobDto Dto,
    string HostFolder,
    int? SeasonId = null,
    int? MovieId = null
);
