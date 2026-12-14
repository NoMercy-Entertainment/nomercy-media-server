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

/// <summary>A user's music playlist was created, edited, deleted, or its tracks or cover changed.</summary>
public sealed class MusicPlaylistChangedEvent : EventBase
{
    public override string Source => "Music";

    public required Guid UserId { get; init; }
    public required Guid PlaylistId { get; init; }
}
