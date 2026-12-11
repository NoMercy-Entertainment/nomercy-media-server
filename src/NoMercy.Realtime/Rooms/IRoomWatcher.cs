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

namespace NoMercy.Realtime.Rooms;

/// <summary>
/// Told when a room gets its first connection and when its last one leaves,
/// so a sender that costs something runs only while someone reads it.
/// </summary>
public interface IRoomWatcher
{
    string Room { get; }

    void Watched();

    void Unwatched();
}
