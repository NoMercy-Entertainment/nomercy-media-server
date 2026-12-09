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
using NoMercy.PluginSdk.Abstractions;

namespace NoMercy.Api.DTOs.Dashboard;

public class PluginRequestedGrantDto
{
    [JsonProperty("kind")]
    public string Kind { get; init; } = string.Empty;

    [JsonProperty("value")]
    public string Value { get; init; } = string.Empty;

    [JsonProperty("reason")]
    public string Reason { get; init; } = string.Empty;

    public static PluginRequestedGrantDto From(PluginGrantDeclaration declared) =>
        new()
        {
            Kind = declared.Kind,
            Value = declared.Value,
            Reason = declared.Reason,
        };
}
