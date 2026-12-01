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

namespace NoMercy.Api.Hubs;

/// <summary>
/// The <c>CastDeviceCommand</c> videoHub method and event: a control press for a casting
/// device, relayed to that device's connection of the same user. <c>Data</c> is a
/// number of seconds for <c>seek</c> and a language for <c>audio</c> and <c>subtitle</c>.
/// </summary>
public class CastDeviceCommandRequest
{
    /// <summary>The commands a casting device understands.</summary>
    public static readonly IReadOnlyList<string> Known =
    [
        "play",
        "pause",
        "seek",
        "audio",
        "subtitle",
        "stop",
        "next",
        "previous",
        "item",
    ];

    [JsonProperty("device_id")]
    public string DeviceId { get; set; } = string.Empty;

    [JsonProperty("command")]
    public string Command { get; set; } = string.Empty;

    [JsonProperty("data")]
    public object? Data { get; set; }
}
