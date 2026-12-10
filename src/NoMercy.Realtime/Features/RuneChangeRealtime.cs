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

using NoMercy.Rune;

namespace NoMercy.Realtime.Features;

/// <summary>Tells the open devices that Rune data changed: a user's change to that user's room, shared data to the server room.</summary>
public sealed class RuneChangeRealtime(IRealtimePublisher publisher) : IChangePublisher
{
    public const string Event = "RuneChange";

    public Task ToUser(string userId, Change change)
    {
        if (!Guid.TryParse(userId, out Guid user))
            return Task.CompletedTask;

        return publisher.ToUser(user, Event, change);
    }

    public Task ToEveryone(Change change) => publisher.ToEveryone(Event, change);
}
