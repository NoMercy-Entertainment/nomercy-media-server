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

/// <summary>Puts the signs of the old device list on the /realtime list, and adds the Cast devices that never ran the app.</summary>
public static class DeviceSigning
{
    public const string CastKind = "chromecast";
    private static readonly IReadOnlyList<string> CastKinds = ["music", "video"];

    public static List<DeviceRegistry.ListedDevice> Signed(
        this IReadOnlyList<DeviceRegistry.ListedDevice> devices,
        IReadOnlyList<DeviceSign> signs,
        Func<string, DeviceRegistry.KnownDevice?> live,
        string? sessionKind
    )
    {
        Dictionary<string, DeviceSign> byId = signs
            .Where(sign => sign.IsRegisteredClient)
            .GroupBy(sign => sign.DeviceId)
            .ToDictionary(group => group.Key, group => group.First());

        IEnumerable<DeviceRegistry.ListedDevice> castOnly = signs
            .Where(sign => !sign.IsRegisteredClient)
            .Where(_ => sessionKind is null || CastKinds.Contains(sessionKind))
            .Select(CastOnly);

        return
        [
            .. devices.Select(device =>
                Signed(device, byId.GetValueOrDefault(device.Id), live(device.Id))
            ),
            .. castOnly,
        ];
    }

    // A new client reports its state on /realtime, an old one on the old device bus: either one counts.
    private static DeviceRegistry.ListedDevice Signed(
        DeviceRegistry.ListedDevice device,
        DeviceSign? sign,
        DeviceRegistry.KnownDevice? live
    ) =>
        device with
        {
            Fingerprint = sign?.Fingerprint,
            Foreground = (live?.Foreground ?? false) || (sign?.Foreground ?? false),
            ScreenOn = (live?.ScreenOn ?? false) || (sign?.ScreenOn ?? false),
            CastReachable = sign?.CastReachable ?? false,
            InOldList = sign is not null,
        };

    private static DeviceRegistry.ListedDevice CastOnly(DeviceSign sign) =>
        new(sign.DeviceId, sign.Name, CastKind, CastKinds, false, sign.LastSeen)
        {
            Lan = sign.Lan,
            Fingerprint = sign.Fingerprint,
            CastReachable = true,
            IsRegisteredClient = false,
            InOldList = true,
        };
}
