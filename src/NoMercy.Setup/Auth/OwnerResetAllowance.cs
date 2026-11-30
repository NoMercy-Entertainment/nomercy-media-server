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

namespace NoMercy.Setup.Auth;

// Opened only by the local management route; held in memory, so a restart closes it.
public sealed class OwnerResetAllowance
{
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(10);

    private readonly TimeProvider _time;
    private readonly Lock _lock = new();
    private DateTimeOffset? _expiresAt;

    public OwnerResetAllowance(TimeProvider? time = null)
    {
        _time = time ?? TimeProvider.System;
    }

    public DateTimeOffset Open()
    {
        lock (_lock)
        {
            DateTimeOffset expiresAt = _time.GetUtcNow() + Window;
            _expiresAt = expiresAt;
            return expiresAt;
        }
    }

    public bool TryConsume()
    {
        lock (_lock)
        {
            if (_expiresAt is not { } expiresAt)
                return false;

            _expiresAt = null;
            return _time.GetUtcNow() < expiresAt;
        }
    }
}
