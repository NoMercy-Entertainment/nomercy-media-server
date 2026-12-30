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

using NoMercy.Encoder.LiveTranscode.Offers;

namespace NoMercy.Api.Services.LiveTranscode;

/// <param name="Offer">The offer of this moment. Null when nothing certain can be said about the file.</param>
/// <param name="Target">The chosen target, or null when it cannot start.</param>
/// <param name="Refusal">Why it cannot start, as a code of the handshake.</param>
public sealed record LiveTargetAnswer(
    PlaybackOffer? Offer,
    OfferTarget? Target = null,
    string? Refusal = null
);
