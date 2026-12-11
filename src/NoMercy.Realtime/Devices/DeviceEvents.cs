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

/// <summary>The device events of the device contract and their payloads, as the kmp app reads them.</summary>
public static class DeviceEvents
{
    public const string Hello = "device.hello";
    public const string Online = "device.online";
    public const string Offline = "device.offline";

    /// <summary>The user's device list changed (a device was forgotten or dropped): read the list again.</summary>
    public const string ListChanged = "device.list_changed";

    /// <summary>A drop notice waits for the user: read the notices.</summary>
    public const string NoticesPending = "device.notices_pending";
}

public sealed record DeviceOnline(
    string DeviceId,
    string Name,
    string Kind,
    IReadOnlyList<string> Kinds,
    DeviceLan? Lan
);

public sealed record DeviceOffline(string DeviceId, DateTimeOffset LastSeen);
