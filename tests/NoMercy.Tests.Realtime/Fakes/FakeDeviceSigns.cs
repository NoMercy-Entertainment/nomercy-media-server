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

using NoMercy.Realtime.Devices;

namespace NoMercy.Tests.Realtime.Fakes;

internal sealed class FakeDeviceSigns : IDeviceSigns
{
    public List<DeviceSign> Signs { get; } = [];

    public Task<IReadOnlyList<DeviceSign>> Of(Guid ownerId) =>
        Task.FromResult<IReadOnlyList<DeviceSign>>(Signs);
}
