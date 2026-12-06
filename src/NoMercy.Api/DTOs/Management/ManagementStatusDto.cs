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

public record ManagementStatusDto
{
    [JsonProperty("status")]
    public string Status { get; set; } = "ok";

    [JsonProperty("server_name")]
    public string ServerName { get; set; } = string.Empty;

    [JsonProperty("version")]
    public string Version { get; set; } = string.Empty;

    [JsonProperty("platform")]
    public string Platform { get; set; } = string.Empty;

    [JsonProperty("architecture")]
    public string Architecture { get; set; } = string.Empty;

    [JsonProperty("os")]
    public string Os { get; set; } = string.Empty;

    [JsonProperty("uptime_seconds")]
    public long UptimeSeconds { get; set; }

    [JsonProperty("start_time")]
    public DateTime StartTime { get; set; }

    [JsonProperty("is_dev")]
    public bool IsDev { get; set; }

    [JsonProperty("auto_start")]
    public bool AutoStart { get; set; }

    [JsonProperty("is_docker")]
    public bool IsDocker { get; set; }

    [JsonProperty("update_available")]
    public bool UpdateAvailable { get; set; }

    [JsonProperty("restart_needed")]
    public bool RestartNeeded { get; set; }

    [JsonProperty("latest_version")]
    public string? LatestVersion { get; set; }

    [JsonProperty("setup_phase")]
    public string? SetupPhase { get; set; }

    /// <summary>
    /// User-facing words for setup_phase from the server's one SetupPhaseWords
    /// table, so the launcher tray shows the same words as the setup page.
    /// Additive: an older launcher ignores them, an older server omits them.
    /// </summary>
    [JsonProperty("setup_label")]
    public string? SetupLabel { get; set; }

    [JsonProperty("setup_detail")]
    public string? SetupDetail { get; set; }

    [JsonProperty("internal_address")]
    public string? InternalAddress { get; set; }

    [JsonProperty("external_address")]
    public string? ExternalAddress { get; set; }

    /// <summary>
    /// Where the app lives (ExternalServicesConfig.AppBaseUrl): the launcher tray
    /// opens the dashboard here, because the server's own address serves the
    /// API, not the client. Additive: an older launcher ignores it.
    /// </summary>
    [JsonProperty("app_url")]
    public string? AppUrl { get; set; }

    /// <summary>This server's id as the app lists it. Additive.</summary>
    [JsonProperty("server_id")]
    public string? ServerId { get; set; }

    /// <summary>Provider keys are only the on-disk cache, not yet confirmed by the API. Additive.</summary>
    [JsonProperty("api_keys_stale")]
    public bool ApiKeysStale { get; set; }

    [JsonProperty("connectivity")]
    public ConnectivityStatusDto? Connectivity { get; set; }

    [JsonProperty("app_status")]
    public AppProcessStatusDto? AppStatus { get; set; }
}
