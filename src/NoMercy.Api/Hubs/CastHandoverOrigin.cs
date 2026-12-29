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

using NoMercy.Database.Models.Users;

namespace NoMercy.Api.Hubs;

// Where a session was before a hand-over to a TV, so a failed launch can put it back.
internal sealed record CastHandoverOrigin(
    bool HadSession,
    string? DeviceId,
    int TimeMs = 0,
    long PositionMark = 0,
    int Volume = 0,
    Device? ActiveDevice = null
);
