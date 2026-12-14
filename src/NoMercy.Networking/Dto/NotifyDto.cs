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
using NoMercy.Events.Media;

namespace NoMercy.Networking.Dto;

public class NotifyDto
{
    [JsonProperty("title")]
    public string Title { get; set; } = string.Empty;

    [JsonProperty("message")]
    public string Message { get; set; } = string.Empty;

    [JsonProperty("type")]
    public string Type { get; set; } = string.Empty;

    [JsonProperty("route")]
    public string? Route { get; set; }

    [JsonProperty("title_key")]
    public string? TitleKey { get; set; }

    [JsonProperty("message_key")]
    public string? MessageKey { get; set; }

    [JsonProperty("args")]
    public IReadOnlyList<string>? Args { get; set; }

    public static NotifyDto Of(UserNotifiedEvent notified) =>
        new()
        {
            Title = notified.Title,
            Message = notified.Message,
            Type = notified.Type,
            Route = notified.Route,
            TitleKey = notified.TitleKey,
            MessageKey = notified.MessageKey,
            Args = notified.Args,
        };
}
