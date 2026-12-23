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

using System.Diagnostics;

namespace NoMercy.Networking.Discovery;

/// <summary>The media server that Windows runs as a service.</summary>
public interface IInstalledServerService
{
    /// <summary>True when the service, not the signed-in user, must run this server.</summary>
    bool Owns(ProcessStartInfo server);

    /// <summary>Starts the service; Windows asks the user for permission.</summary>
    Task<bool> StartAsync(CancellationToken cancellationToken = default);
}
