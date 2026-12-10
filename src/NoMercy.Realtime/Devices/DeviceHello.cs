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

/// <summary>What a device says about itself once per connection (device contract, section 1).</summary>
public sealed record DeviceHello
{
    public string? Name { get; init; }
    public string? Kind { get; init; }
    public DeviceApp? App { get; init; }
    public DeviceLan? Lan { get; init; }
    public DeviceCapabilities? Capabilities { get; init; }
}

public sealed record DeviceApp
{
    public string? Platform { get; init; }
    public string? Version { get; init; }
}

public sealed record DeviceLan
{
    public required string Ip { get; init; }
    public required int Port { get; init; }
}

public sealed record DeviceCapabilities
{
    public bool Screen { get; init; }
    public AudioCapabilities? Audio { get; init; }
    public IReadOnlyList<string> Input { get; init; } = [];
    public IReadOnlyList<string> Kinds { get; init; } = [];
    public VideoCapabilities? Video { get; init; }
    public bool CastTarget { get; init; }
}

public sealed record VideoCapabilities
{
    public int MaxHeight { get; init; }
    public IReadOnlyList<string> Hdr { get; init; } = [];
    public IReadOnlyList<string> Codecs { get; init; } = [];
}

public sealed record AudioCapabilities
{
    public IReadOnlyList<string> Codecs { get; init; } = [];
    public int Channels { get; init; }
}
