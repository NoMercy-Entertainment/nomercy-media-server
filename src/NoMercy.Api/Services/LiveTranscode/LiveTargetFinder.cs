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

using NoMercy.Api.Controllers.V1.Streaming.Dtos;
using NoMercy.Api.Services.Video;
using NoMercy.Encoder.LiveTranscode.Offers;

namespace NoMercy.Api.Services.LiveTranscode;

/// <inheritdoc />
public sealed class LiveTargetFinder(PlaybackOfferService offers) : ILiveTargetFinder
{
    // The live command and its route write only these pieces.
    private const string PlayableContainer = "hls_ts";

    public async Task<LiveTargetAnswer> FindAsync(
        Ulid videoFileId,
        LiveSessionChoiceDto choice,
        CancellationToken ct
    )
    {
        Dictionary<Ulid, PlaybackOffer> found = await offers.FindAsync([videoFileId], ct);
        return found.TryGetValue(videoFileId, out PlaybackOffer? offer)
            ? Judge(offer, choice)
            : new(Offer: null);
    }

    internal static LiveTargetAnswer Judge(PlaybackOffer offer, LiveSessionChoiceDto choice)
    {
        OfferTarget? target = offer.Targets.Find(target => target.Id == choice.TargetId);
        if (offer.OfferId != choice.OfferId || target is null)
            return new(offer, Refusal: HandshakeCodes.OfferStale);

        return target.Container == PlayableContainer
            ? new(offer, target)
            : new(offer, Refusal: HandshakeCodes.ServerCannotMake);
    }
}
