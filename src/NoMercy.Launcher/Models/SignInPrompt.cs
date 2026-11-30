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

/// <summary>The device-code sign-in prompt the server publishes on its boot channel.</summary>
public class SignInPrompt
{
    [JsonProperty("state")]
    public string State { get; set; } = "none";

    [JsonProperty("user_code")]
    public string? UserCode { get; set; }

    [JsonProperty("verification_uri")]
    public string? VerificationUri { get; set; }

    [JsonProperty("verification_uri_complete")]
    public string? VerificationUriComplete { get; set; }

    [JsonProperty("expires_at")]
    public DateTime? ExpiresAt { get; set; }

    /// <summary>The server can start a sign-in now; older servers omit it and are always ready.</summary>
    [JsonProperty("ready")]
    public bool Ready { get; set; } = true;

    public bool IsOpen => State == "open";

    public bool NeedsSignIn => State is "none" or "expired";
}
