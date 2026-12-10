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

namespace NoMercy.Events.Music;

/// <summary>A listener started a whole list: an album, a playlist, a radio, an artist.</summary>
public sealed class MusicListStartedEvent : EventBase
{
    public override string Source => "Music";

    public required Guid UserId { get; init; }
    public Ulid? DeviceId { get; init; }

    /// <summary>The list kind the client sent: "album", "playlist", "radio", "artist".</summary>
    public required string ListType { get; init; }
    public required Guid ListId { get; init; }
    public string? FirstTrack { get; init; }
}
