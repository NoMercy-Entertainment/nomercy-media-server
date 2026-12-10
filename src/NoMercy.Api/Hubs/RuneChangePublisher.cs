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

using Microsoft.AspNetCore.SignalR;
using NoMercy.Rune;
using NoMercy.Rune.Engine;

namespace NoMercy.Api.Hubs;

/// <summary>
/// The old route of a Rune change, over the device hub. It goes when web, cast and kmp listen on /realtime (step 3).
/// </summary>
public sealed class RuneChangePublisher(IHubContext<DeviceHub> hub) : IChangePublisher
{
    public const string Method = "RuneChange";

    public Task ToUser(Guid userId, Change change) =>
        hub.Clients.User(userId.ToString()).SendAsync(Method, Text(change));

    public Task ToEveryone(Change change) => hub.Clients.All.SendAsync(Method, Text(change));

    // The engine's own JSON, not the hub's settings: the client reads it like the change of a write answer.
    private static string Text(Change change) => RuneJson.Write(change);
}
