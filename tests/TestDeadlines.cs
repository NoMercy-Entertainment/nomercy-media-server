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

namespace NoMercy.Tests;

/// <summary>Time limits for tests that wait for something to happen.</summary>
internal static class TestDeadlines
{
    /// <summary>
    /// For a wait that ends as soon as the expected thing happens. Only a broken build uses it
    /// up, so it is long enough for a CI machine that runs every test assembly at once.
    /// </summary>
    internal static readonly TimeSpan SafetyNet = TimeSpan.FromSeconds(30);
}
