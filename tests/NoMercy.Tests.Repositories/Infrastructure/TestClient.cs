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

using NoMercy.Rune;

namespace NoMercy.Tests.Repositories.Infrastructure;

internal static class TestClient
{
    /// <summary>The seeded user on a desktop, as the engine reads it from a request.</summary>
    public static ClientInfo Caller() =>
        new(
            new(SeedConstants.UserId.ToString(), new HashSet<string>()),
            new(Screen.Desktop, Input.Touch, new HashSet<string>()),
            "en",
            "US"
        );
}
