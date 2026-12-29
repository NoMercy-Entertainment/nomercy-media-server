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

namespace NoMercy.Api.Hubs;

/// <summary>One hand-off to a TV that has not yet been seen to work or fail.</summary>
internal sealed class CastHandover(
    CastHandoverOrigin origin,
    string targetDeviceId,
    bool followsUnconfirmed
)
{
    public CastHandoverOrigin Origin { get; } = origin;

    public string TargetDeviceId { get; } = targetDeviceId;

    /// <summary>An older hand-off was still open, so the TV may never have had the session.</summary>
    public bool FollowsUnconfirmed { get; } = followsUnconfirmed;

    // The position stamp and volume the hand-off left behind: anything else is the user's.
    public long HandedPositionMark { get; set; }

    public int HandedVolume { get; set; }
}
