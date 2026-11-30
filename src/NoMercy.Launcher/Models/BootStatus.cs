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

namespace NoMercy.Launcher.Models;

/// <summary>What the server's boot channel reports before the API is up.</summary>
public class BootStatus
{
    [JsonProperty("sign_in")]
    public SignInPrompt SignIn { get; set; } = new();

    [JsonProperty("steps")]
    public List<BootStepInfo> Steps { get; set; } = [];

    [JsonProperty("last_error")]
    public string? LastError { get; set; }
}

public class BootStepInfo
{
    [JsonProperty("id")]
    public string Id { get; set; } = string.Empty;

    [JsonProperty("label")]
    public string Label { get; set; } = string.Empty;

    /// <summary>The label in the past tense, shown once the step is done; older servers omit it.</summary>
    [JsonProperty("done_label")]
    public string? DoneLabel { get; set; }

    /// <summary>waiting, running, done or failed.</summary>
    [JsonProperty("state")]
    public string State { get; set; } = "waiting";

    [JsonProperty("detail")]
    public string? Detail { get; set; }
}
