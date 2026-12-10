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

namespace NoMercy.Realtime.Devices;

/// <summary>Which field of a hello is wrong, so the client can say what to fix.</summary>
public static class DeviceHelloRules
{
    public static readonly IReadOnlySet<string> DeviceKinds = new HashSet<string>
    {
        "phone",
        "tablet",
        "tv",
        "desktop",
        "web",
        "speaker",
    };

    /// <summary>The first field that fails, or null when the hello is complete.</summary>
    public static string? FirstInvalidField(DeviceHello? hello) =>
        hello switch
        {
            null => "payload",
            { Name: null or "" } => "name",
            { Kind: null } => "kind",
            _ when !DeviceKinds.Contains(hello.Kind) => "kind",
            { App.Platform: null or "" } => "app.platform",
            { App.Version: null or "" } => "app.version",
            { Capabilities: null } => "capabilities",
            { Capabilities.Kinds.Count: 0 } => "capabilities.kinds",
            _ => null,
        };
}
