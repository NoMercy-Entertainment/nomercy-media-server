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

namespace NoMercy.Encoder.LiveTranscode;

/// <summary>Finds a session that a crashed or reloaded player left behind.</summary>
public interface IUnwatchedSessionFinder
{
    /// <returns>
    /// The session of this user without a watcher or without a recent piece request; of several, the one
    /// that asked for a piece longest ago. Null when all of them are really being watched.
    /// </returns>
    string? Find(string userId);
}
