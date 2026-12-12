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

using NoMercy.Realtime.Callers;

namespace NoMercy.Realtime.Rooms;

/// <summary>The join rule of one room kind. A feature registers its own, so the kinds and their rights stay together.</summary>
public interface IRoomAccess
{
    string Kind { get; }

    /// <summary>Whether the caller may join the room of this kind; <paramref name="id"/> is the part after the kind.</summary>
    bool CanJoin(RealtimeCaller caller, string id);
}
