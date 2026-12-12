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

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NoMercy.NmSystem.NewtonSoftConverters;

namespace NoMercy.Service.Realtime;

/// <summary>Reads the arguments of a /realtime playback request; the keys are the old hub parameter names.</summary>
internal static class PlaybackPayload
{
    public static readonly JsonSerializer Serializer = JsonSerializer.Create(JsonHelper.Settings);

    public static JToken? Member(JToken? payload, string name) =>
        payload switch
        {
            JObject members => members[name],
            _ => null,
        };

    public static T? Arg<T>(JToken? payload, string name) =>
        Member(payload, name) switch
        {
            { } value => value.ToObject<T>(Serializer),
            _ => default,
        };
}
