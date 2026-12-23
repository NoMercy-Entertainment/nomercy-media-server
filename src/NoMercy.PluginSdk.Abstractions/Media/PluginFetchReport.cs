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

/// <summary>What one fetch of a media link came to, for the plugin that minted it (ABI 13.2).</summary>
public sealed record PluginFetchReport
{
    /// <summary>The link's own address, or the child's own for a playlist's child.</summary>
    public required Uri Url { get; init; }

    public required PluginFetchOutcome Outcome { get; init; }

    /// <summary>The provider's HTTP status, or null when it never answered.</summary>
    public int? StatusCode { get; init; }

    /// <summary>The bytes the provider sent, before any playlist rewriting.</summary>
    public long Bytes { get; init; }

    /// <summary>From the request to the end, the viewer's own pauses included.</summary>
    public TimeSpan Duration { get; init; }
}
