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
using Moq;
using NoMercy.Realtime;
using NoMercy.Realtime.Callers;

namespace NoMercy.Tests.Realtime.Fakes;

internal static class OpenConnection
{
    /// <summary>Opens a connection with this id for the caller in the connection list.</summary>
    public static void Of(
        RealtimeConnections connections,
        string connectionId,
        RealtimeCaller caller
    )
    {
        Mock<HubCallerContext> context = new();
        context.SetupGet(hub => hub.ConnectionId).Returns(connectionId);
        connections.Open(context.Object, caller);
    }
}
