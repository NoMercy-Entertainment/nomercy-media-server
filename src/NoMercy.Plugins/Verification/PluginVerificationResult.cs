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

namespace NoMercy.PluginSdk.Verification;

public class PluginVerificationResult
{
    public required bool Verified { get; init; }
    public required bool Trusted { get; init; }
    public List<string> Failures { get; init; } = [];

    /// <summary>What each stage decided, by its name.</summary>
    public IReadOnlyDictionary<string, PluginStageOutcome> Outcomes { get; init; } =
        new Dictionary<string, PluginStageOutcome>();
}
