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

namespace NoMercy.PluginSdk.Abstractions;

/// <summary>How the server's fetch of one media link ended (ABI 13.2).</summary>
public enum PluginFetchOutcome
{
    /// <summary>The provider sent everything it had.</summary>
    Whole,

    /// <summary>The provider stopped sending without closing, so the server ended the answer.</summary>
    Silent,

    /// <summary>The provider could not be reached, or the connection broke.</summary>
    Broken,

    /// <summary>The provider answered with an error status.</summary>
    Refused,

    /// <summary>The viewer stopped reading: a seek, a channel change or a closed player.</summary>
    ViewerLeft,
}
