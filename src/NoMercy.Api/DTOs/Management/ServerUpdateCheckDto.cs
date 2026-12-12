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

namespace NoMercy.Api.DTOs.Management;

/// <summary>
/// The answer of GET dashboard/server/update/check. camelCase on purpose: clients already
/// read <c>updateAvailable</c>, and the new fields only add to it.
/// </summary>
public record ServerUpdateCheckDto
{
    [JsonProperty("updateAvailable")]
    public bool UpdateAvailable { get; init; }

    [JsonProperty("latestVersion")]
    public string? LatestVersion { get; init; }

    [JsonProperty("currentVersion")]
    public string CurrentVersion { get; init; } = string.Empty;

    /// <summary>stable, beta or nightly.</summary>
    [JsonProperty("channel")]
    public string Channel { get; init; } = string.Empty;

    [JsonProperty("restartNeeded")]
    public bool RestartNeeded { get; init; }

    /// <summary>True only for the owner, the one user who may start an update.</summary>
    [JsonProperty("canInstall")]
    public bool CanInstall { get; init; }

    /// <summary>container, package, installer, launcher, cli or unknown.</summary>
    [JsonProperty("deployment")]
    public string Deployment { get; init; } = string.Empty;
}
