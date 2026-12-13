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

using Microsoft.Extensions.Logging;

namespace NoMercy.Authorization;

/// <summary>The one line every rights check writes. It holds the decision, the key and the user id, never a token, email or name.</summary>
public static class RightsLog
{
    public const LogLevel AllowedLevel = LogLevel.Debug;
    public const LogLevel DeniedLevel = LogLevel.Information;
    public const string Allowed = "allowed";
    public const string Denied = "denied";

    /// <summary>Writes the decision line and returns <paramref name="held"/> unchanged.</summary>
    public static bool Write(ILogger? logger, bool held, string key, Guid? userId)
    {
        (LogLevel level, string decision) = held switch
        {
            true => (AllowedLevel, Allowed),
            false => (DeniedLevel, Denied),
        };

        logger?.Log(level, "Rights {Decision} {Key} for {UserId}", decision, key, userId);

        return held;
    }
}
