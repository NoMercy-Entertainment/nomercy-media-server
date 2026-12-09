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

namespace NoMercy.Events.Plugins;

/// <summary>A running plugin asked the owner for something it was not yet given.</summary>
public sealed class PluginGrantRequestedEvent : EventBase
{
    public override string Source => "PluginGrants";

    public required string PluginId { get; init; }
    public required string Kind { get; init; }
    public required string Value { get; init; }
}
