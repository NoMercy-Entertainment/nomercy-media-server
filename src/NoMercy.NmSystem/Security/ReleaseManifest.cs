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

namespace NoMercy.NmSystem.Security;

/// <summary>
/// Represents the release manifest produced by the CI pipeline.
/// </summary>
public sealed class ReleaseManifest
{
    [JsonProperty("version")]
    public string Version { get; set; } = string.Empty;

    [JsonProperty("commit_sha")]
    public string CommitSha { get; set; } = string.Empty;

    [JsonProperty("build_timestamp")]
    public string BuildTimestamp { get; set; } = string.Empty;

    [JsonProperty("assets")]
    public ManifestAsset[] Assets { get; set; } = [];
}
