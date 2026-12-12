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
using NoMercy.Realtime.Transfer;

namespace NoMercy.Realtime.Guests;

/// <summary>Ends a guest grant at once: its connections leave every room and close; its next join is refused.</summary>
public sealed class GuestRevocation(
    RealtimeConnections connections,
    IHubContext<RealtimeHub> hub,
    IRealtimePublisher publisher
)
{
    public Task Revoke(string grantId) => Close(connections.Revoke(grantId));

    /// <summary>Closes every open guest whose grant matches; a later guest of the same grant is decided by the grant source.</summary>
    public Task RevokeMatching(Func<string, bool> grantMatches) =>
        Close(connections.TakeOffGuests(grantMatches));

    private async Task Close(IEnumerable<RealtimeConnections.Connection> closing)
    {
        foreach (RealtimeConnections.Connection connection in closing)
        {
            // Every device of the grant stops the session it holds before it is closed.
            string grantId = connection.Caller.GrantId ?? connection.Id;
            TransferStop stop = new($"revoke:{grantId}", grantId);
            await publisher.ToConnection(
                connection.Id,
                connection.Rooms.FirstOrDefault() ?? grantId,
                TransferEvents.Stop,
                stop
            );

            foreach (string room in connection.Rooms)
                await hub.Groups.RemoveFromGroupAsync(connection.Id, room);

            connection.Context.Abort();
        }
    }
}
