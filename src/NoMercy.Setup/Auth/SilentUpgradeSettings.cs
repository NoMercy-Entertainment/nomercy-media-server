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

using NoMercy.NmSystem.SystemCalls;

namespace NoMercy.Setup.Auth;

// Policy values for the silent upgrade from an online sign-in to an offline token.
public sealed class SilentUpgradeSettings
{
    public static SilentUpgradeSettings Current { get; } = new();

    // How long to wait for the browser to reach /sso-callback before the attempt counts as failed.
    public TimeSpan CallbackWait { get; set; } = TimeSpan.FromSeconds(45);

    // How many attempts one sign-in gets; each token refresh retries until this is reached.
    public int MaxAttempts { get; set; } = 3;

    // The Launcher signed the user in through its own window: no browser tab after that.
    public bool LauncherOwnsSignIn { get; set; } =
        ServerRestartPlan.IsLauncherStarted(Environment.GetEnvironmentVariable);
}
