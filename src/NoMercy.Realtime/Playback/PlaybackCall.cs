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
using NoMercy.Realtime.Callers;

namespace NoMercy.Realtime.Playback;

/// <summary>One playback request: whose session it acts on and who asked, from which device and connection.</summary>
public sealed record PlaybackCall(
    Guid OwnerId,
    string? DeviceId,
    string ConnectionId,
    string Method,
    JToken? Payload,
    string? AcceptLanguage = null,
    string? Language = null,
    string Country = RealtimeCaller.DefaultCountry,
    string? Bearer = null
);
