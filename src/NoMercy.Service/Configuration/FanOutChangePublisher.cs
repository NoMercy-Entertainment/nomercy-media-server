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

namespace NoMercy.Service.Configuration;

/// <summary>Sends each Rune change on /realtime and on the old device hub, until the clients listen on /realtime only.</summary>
public sealed class FanOutChangePublisher(IChangePublisher realtime, IChangePublisher deviceHub)
    : IChangePublisher
{
    public Task ToUser(string userId, Change change) =>
        Task.WhenAll(realtime.ToUser(userId, change), deviceHub.ToUser(userId, change));

    public Task ToEveryone(Change change) =>
        Task.WhenAll(realtime.ToEveryone(change), deviceHub.ToEveryone(change));
}
