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

namespace NoMercy.Networking.Discovery;

/// <summary>
/// Present on a connection that arrived on the local management pipe or Unix socket.
/// Only those listeners set it; a connection without it is not local management.
/// </summary>
public sealed class LocalManagementTransportFeature
{
    public static LocalManagementTransportFeature Instance { get; } = new();

    private LocalManagementTransportFeature() { }
}
