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

using Newtonsoft.Json.Linq;
using NoMercy.Realtime.Callers;
using NoMercy.Realtime.Features;
using NoMercy.Realtime.Rooms;
using NoMercy.Rune;
using NoMercy.Rune.Realtime;

namespace NoMercy.Realtime.Playback;

/// <summary>The playback requests of one room kind (video or music) on /realtime, for the user's own session or a party's.</summary>
public sealed class PlaybackRealtime(
    PlaybackKind playback,
    IPlaybackCommands commands,
    IPartyHosts parties,
    IRealtimePublisher publisher
) : IRealtimeFeature
{
    public string Kind => playback.RoomKind;

    public async Task<RealtimeReply> Handle(
        RealtimeCaller caller,
        string connectionId,
        Envelope envelope,
        CancellationToken ct = default
    )
    {
        if (!playback.Methods.TryGetValue(envelope.Event, out PlaybackMethod? known))
            return Refusal.Of(404, "Unknown playback event", envelope.Event);

        if (caller.IsGuest && !caller.Permissions.Contains(known.Permission))
            return Refusal.Of(403, "A party guest has not been given this request", envelope.Event);

        string method = known.Name;

        if (SessionOf(caller) is not { } sessionId || RoomNames.IdOf(envelope.Topic) != sessionId)
            return Refusal.Of(403, "A request acts only on the caller's own session", null);

        if (OwnerOf(caller, sessionId) is not { } owner)
            return Refusal.Of(403, "This party has no host on this server", null);

        PlaybackResult result = await commands.Run(
            playback,
            CallOf(owner, caller, connectionId, method, envelope)
        );

        if (result.State is not null)
            await publisher.ToConnection(
                connectionId,
                envelope.Topic,
                playback.StateEvent,
                result.State
            );

        return result.Status switch
        {
            < 300 => RealtimeReply.Accepted(),
            _ => Refusal.Of(result.Status, result.Detail ?? "The request failed", method),
        };
    }

    private static PlaybackCall CallOf(
        Guid owner,
        RealtimeCaller caller,
        string connectionId,
        string method,
        Envelope envelope
    ) =>
        new(
            owner,
            caller.DeviceId,
            connectionId,
            method,
            envelope.Payload,
            caller.AcceptLanguage,
            caller.Language,
            caller.Country,
            caller.Bearer
        );

    private static string? SessionOf(RealtimeCaller caller) =>
        caller switch
        {
            { IsGuest: true } => caller.PartyId,
            { UserId: { } userId } => userId.ToString(),
            _ => null,
        };

    private Guid? OwnerOf(RealtimeCaller caller, string sessionId) =>
        caller.IsGuest switch
        {
            true => parties.HostOf(sessionId),
            false => caller.UserId,
        };
}
