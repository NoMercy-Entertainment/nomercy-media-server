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

namespace NoMercy.Pages.Dashboard.Tables;

/// <summary>The sort event of a table: the column key and the new direction. Sent as the body of the table slot.</summary>
public record TableSort
{
    [JsonProperty("key")]
    public string Key { get; init; } = string.Empty;

    [JsonProperty("descending")]
    public bool Descending { get; init; }
}
