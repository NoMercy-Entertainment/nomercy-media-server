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

namespace NoMercy.Events.Media;

/// <summary>A video list of a user was created, renamed or deleted, or an item was added, removed or moved.</summary>
public sealed class VideoListChangedEvent : EventBase
{
    public override string Source => "Media";

    public required Guid UserId { get; init; }
    public required Guid ListId { get; init; }
}
