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

// These limits mirror nomercy-tv's StoreAccountDevicesRequest.
public static class AccountDeviceLimits
{
    public const int DeviceIdLength = 255;
    public const int NameLength = 255;
    public const int KindsCount = 50;
    public const int KindLength = 100;
}
