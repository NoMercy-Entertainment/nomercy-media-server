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

namespace NoMercy.Events.Playback;

/// <summary>A video stream started, resumed or stopped, with how the server feeds it and why.</summary>
public sealed class PlaybackStreamEvent : EventBase
{
    public override string Source => "Playback";

    public required StreamPhase Phase { get; init; }
    public required PlaybackMethod Method { get; init; }
    public string? Reason { get; init; }

    public required Guid UserId { get; init; }
    public Ulid? DeviceId { get; init; }
    public required Ulid MediaId { get; init; }

    /// <summary>What the owner reads beside the method: title, device, quality, session.</summary>
    public IReadOnlyDictionary<string, object?> Details { get; init; } =
        new Dictionary<string, object?>();
}
