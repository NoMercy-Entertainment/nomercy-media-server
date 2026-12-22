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

namespace NoMercy.Database;

/// <summary>Turns a track's stream description into the JSON text its column stores, and back.</summary>
internal static class MetadataJson
{
    private static readonly JsonSerializerSettings StoreSettings = new()
    {
        NullValueHandling = NullValueHandling.Ignore,
    };

    public static T? Read<T>(string? json)
        where T : class
    {
        return json switch
        {
            not null => JsonConvert.DeserializeObject<T>(json),
            _ => null,
        };
    }

    public static string? Write<T>(T? value)
        where T : class
    {
        return value switch
        {
            not null => JsonConvert.SerializeObject(value, Formatting.None, StoreSettings),
            _ => null,
        };
    }
}
