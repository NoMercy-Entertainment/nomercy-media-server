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

/// <summary>Told when a connection enters or leaves a room of its kind, so a service can count who watches.</summary>
public interface IRoomPresence
{
    string Kind { get; }

    void Joined(string connectionId, string room);

    void Left(string connectionId, string room);

    /// <summary>The connection closed while in rooms of this kind. A close is not a leave: the service may keep what the connection watched for a grace period.</summary>
    void Closed(string connectionId);
}
