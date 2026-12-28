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

using Newtonsoft.Json;

namespace NoMercy.Api.Controllers.V1.Streaming.Dtos;

/// <summary>The target of an offer that the player wants the server to make.</summary>
public record LiveSessionChoiceDto(
    [property: JsonProperty("offer_id")] string? OfferId,
    [property: JsonProperty("target_id")] string? TargetId,
    // A session of the same user that ends before this one starts.
    [property: JsonProperty("replaces_session_id")] string? ReplacesSessionId = null,
    [property: JsonProperty("because")] LiveSessionChoiceReasonDto? Because = null
);
