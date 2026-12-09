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

namespace NoMercy.Api.Plugins;

/// <summary>
/// Tells the owner about a newer plugin or server version, once per version.
/// Every path that learns of an update (start, the 6-hour check, a manual
/// refresh) calls this one step, so a found update is never silent.
/// </summary>
public interface IUpdateAnnouncer
{
    Task AnnounceAsync(CancellationToken ct);
}
