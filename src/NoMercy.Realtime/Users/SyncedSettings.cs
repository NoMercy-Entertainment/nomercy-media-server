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

using NoMercy.Rune.Realtime;

namespace NoMercy.Realtime.Users;

/// <summary>The last sent change of each synced setting, per user, as the stamped envelope the user room heard.</summary>
public sealed class SyncedSettings
{
    public void Keep(Guid userId, string name, Envelope sent) { }

    public IReadOnlyList<Envelope> Since(Guid userId, long seen) => [];
}
