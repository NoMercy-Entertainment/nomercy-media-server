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

namespace NoMercy.Realtime.Users;

/// <summary>The commands sent to a user room: a synced setting changed on one of the user's devices.</summary>
public sealed class UserRealtime(
    IRealtimePublisher publisher,
    SyncedSettings settings,
    RealtimeOptions options
) : IRealtimeFeature
{
    public string Kind => RoomNames.UserKind;

    public Task<RealtimeReply> Handle(
        RealtimeCaller caller,
        string connectionId,
        Envelope envelope
    ) =>
        envelope.Event switch
        {
            UserEvents.SettingChanged => SettingChanged(caller, connectionId, envelope),
            _ => Task.FromResult(Refused(404, "Unknown user event", envelope.Event)),
        };

    public IReadOnlyList<Envelope> CatchUp(RealtimeCaller caller, string room, long seen) =>
        IsOwnRoom(caller, room) switch
        {
            true => settings.Since(caller.UserId!.Value, seen),
            false => [],
        };

    private async Task<RealtimeReply> SettingChanged(
        RealtimeCaller caller,
        string connectionId,
        Envelope envelope
    )
    {
        // The hub checks the room as well; a user changes only their own settings.
        if (!IsOwnRoom(caller, envelope.Topic))
            return Refused(403, "A user changes only their own settings", null);

        if (
            SettingChangeRules.FirstInvalidField(envelope.Payload, options.UserSettings) is
            { } field
        )
            return Refused(400, "Invalid setting change", field);

        string name = envelope.Payload!.Value<string>(SettingChangeRules.NameField)!;
        JObject change = new()
        {
            [SettingChangeRules.NameField] = name,
            [SettingChangeRules.ValueField] = envelope.Payload[
                SettingChangeRules.ValueField
            ]!.DeepClone(),
        };

        Envelope sent = await publisher.ToRoomExcept(
            envelope.Topic,
            connectionId,
            UserEvents.SettingChanged,
            change
        );
        settings.Keep(caller.UserId!.Value, name, sent);

        return RealtimeReply.Accepted();
    }

    private static bool IsOwnRoom(RealtimeCaller caller, string room) =>
        caller.UserId is { } userId && room == RoomNames.User(userId);

    private static RealtimeReply Refused(int status, string title, string? detail) =>
        RealtimeReply.Refused(
            new Problem
            {
                Status = status,
                Title = title,
                Detail = detail,
            }
        );
}
