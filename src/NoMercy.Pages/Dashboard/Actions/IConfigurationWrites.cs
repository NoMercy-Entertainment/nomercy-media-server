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

/// <summary>
/// The settings of the server the configuration page shows and saves. On a save a null part is left as it is
/// and a port of 0 leaves the port as it is, the same as the old PATCH route.
/// </summary>
public sealed record ServerSettings
{
    [JsonProperty("name")] public string? Name { get; init; }
    [JsonProperty("internal_port")] public int? InternalPort { get; init; }
    [JsonProperty("external_port")] public int? ExternalPort { get; init; }
    [JsonProperty("library_workers")] public int? LibraryWorkers { get; init; }
    [JsonProperty("import_workers")] public int? ImportWorkers { get; init; }
    [JsonProperty("extras_workers")] public int? ExtrasWorkers { get; init; }
    [JsonProperty("encoder_workers")] public int? EncoderWorkers { get; init; }
    [JsonProperty("cron_workers")] public int? CronWorkers { get; init; }
    [JsonProperty("image_workers")] public int? ImageWorkers { get; init; }
    [JsonProperty("file_workers")] public int? FileWorkers { get; init; }
    [JsonProperty("music_workers")] public int? MusicWorkers { get; init; }
    [JsonProperty("swagger")] public bool? Swagger { get; init; }
    [JsonProperty("allow_adult_content")] public bool? AllowAdultContent { get; init; }
    [JsonProperty("use_synthesized_dns")] public bool? UseSynthesizedDns { get; init; }
    [JsonProperty("update_channel")] public string? UpdateChannel { get; init; }
}

/// <summary>The server settings writes of the dashboard, with the code the old configuration route uses.</summary>
public interface IConfigurationWrites
{
    Task<ServerSettings> Read(CancellationToken ct);

    /// <summary>Saves the parts that are set. The data tells whether a port change needs a restart.</summary>
    Task<WriteResult<bool>> Save(Guid userId, ServerSettings settings, CancellationToken ct);
}
