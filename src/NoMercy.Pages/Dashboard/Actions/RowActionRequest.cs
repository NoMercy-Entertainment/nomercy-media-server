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

namespace NoMercy.Pages.Dashboard.Actions;

/// <summary>What a table sends when the user presses a row action: the row and the action key.</summary>
public sealed record RowActionRequest
{
    [JsonProperty("rowId")]
    public string RowId { get; init; } = string.Empty;

    [JsonProperty("action")]
    public string Action { get; init; } = string.Empty;

    /// <summary>The one value an action takes, such as a new position; absent for the others.</summary>
    [JsonProperty("value")]
    public string? Value { get; init; }
}
