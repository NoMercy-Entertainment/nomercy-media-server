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

namespace NoMercy.Api.Services.Playback;

/// <summary>Who sends a playback command and how to answer: the one input of the video and music command services, whatever door it came in by.</summary>
public sealed record PlaybackCaller(
    Guid UserId,
    string ConnectionId,
    string Language,
    string Country,
    string? AcceptLanguage,
    string? Bearer,
    string Endpoint
);
